// ============================================================================
//  AudioMute.cs -- 按「进程」静音 Windows 音频会话（E2E 自动化专用）
//
//  为什么需要：
//    实机 E2E 会真的启动游戏，游戏有 BGM/音效；而 F9 切后端时，模组有可能切到
//    SAPI（进程内合成），那一句会通过默认输出设备真的念出来。为了满足
//    「全程不打扰用户」，我们在启动后把**游戏进程**的音频会话静音 —— 只动这一个
//    AudioSession，不碰系统音量、不碰 NVDA 自己的会话，退出即恢复。
//
//  实现：CoreAudio 的 IAudioSessionManager2 -> IAudioSessionEnumerator ->
//        IAudioSessionControl2.GetProcessId() -> ISimpleAudioVolume.SetMute()。
//        Vtable 顺序按 Windows SDK 的接口声明严格排列（未用到的方法也占位，
//        因为 COM 是靠槽位序号调用的，少声明一个就会调错函数）。
//
//  用法（PowerShell）：
//    Add-Type -Path tools\e2e\AudioMute.cs
//    [SopE2E.AudioMute]::SetMute($gamePid, $true)     # 返回被静音的会话数
//    [SopE2E.AudioMute]::IsMuted($gamePid)            # 返回处于静音状态的会话数
// ============================================================================

using System;
using System.Runtime.InteropServices;

namespace SopE2E
{
    internal enum EDataFlow { eRender = 0, eCapture = 1, eAll = 2 }
    internal enum ERole { eConsole = 0, eMultimedia = 1, eCommunications = 2 }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(EDataFlow dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams,
                     [MarshalAs(UnmanagedType.Interface)] out IAudioSessionManager2 ppInterface);
    }

    [ComImport, Guid("BFA971F1-4D5E-40BB-935E-967039BFBEE4"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager
    {
        int GetAudioSessionControl(IntPtr sessionGuid, int streamFlags, out IntPtr sessionControl);
        int GetSimpleAudioVolume(IntPtr sessionGuid, int streamFlags, out ISimpleAudioVolume audioVolume);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr sessionGuid, int streamFlags, out IntPtr sessionControl);
        int GetSimpleAudioVolume(IntPtr sessionGuid, int streamFlags, out ISimpleAudioVolume audioVolume);
        int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        int RegisterSessionNotification(IntPtr notification);
        int UnregisterSessionNotification(IntPtr notification);
        int RegisterDuckNotification(string sessionId, IntPtr duckNotification);
        int UnregisterDuckNotification(string sessionId);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        int GetCount(out int sessionCount);
        int GetSession(int sessionCount, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl
    {
        int GetState(out int state);
        int GetDisplayName(out IntPtr name);
        int SetDisplayName(string value, ref Guid eventContext);
        int GetIconPath(out IntPtr path);
        int SetIconPath(string value, ref Guid eventContext);
        int GetGroupingParam(out Guid groupingParam);
        int SetGroupingParam(ref Guid groupingParam, ref Guid eventContext);
        int RegisterAudioSessionNotification(IntPtr newNotifications);
        int UnregisterAudioSessionNotification(IntPtr newNotifications);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl2
    {
        // IAudioSessionControl 的 9 个方法必须原样占位
        int GetState(out int state);
        int GetDisplayName(out IntPtr name);
        int SetDisplayName(string value, ref Guid eventContext);
        int GetIconPath(out IntPtr path);
        int SetIconPath(string value, ref Guid eventContext);
        int GetGroupingParam(out Guid groupingParam);
        int SetGroupingParam(ref Guid groupingParam, ref Guid eventContext);
        int RegisterAudioSessionNotification(IntPtr newNotifications);
        int UnregisterAudioSessionNotification(IntPtr newNotifications);
        // 自己的 5 个
        int GetSessionIdentifier(out IntPtr retVal);
        int GetSessionInstanceIdentifier(out IntPtr retVal);
        int GetProcessId(out uint retVal);
        int IsSystemSoundsSession();
        int SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimpleAudioVolume
    {
        int SetMasterVolume(float level, ref Guid eventContext);
        int GetMasterVolume(out float level);
        int SetMute(bool mute, ref Guid eventContext);
        int GetMute(out bool mute);
    }

    public static class AudioMute
    {
        private const int CLSCTX_ALL = 23;

        /// <summary>对指定进程的每个音频会话设置/取消静音，返回被改动的会话数。</summary>
        public static int SetMute(int pid, bool mute)
        {
            int changed = 0;
            var roles = new[] { ERole.eMultimedia, ERole.eConsole };
            foreach (var role in roles)
            {
                changed += Apply(pid, mute, role);
            }
            return changed;
        }

        /// <summary>返回该进程当前处于静音状态的会话数（用于验证静音真的生效）。</summary>
        public static int IsMuted(int pid)
        {
            int n = 0;
            var roles = new[] { ERole.eMultimedia, ERole.eConsole };
            foreach (var role in roles)
            {
                n += Apply(pid, false, role, inspectOnly: true);
            }
            return n;
        }

        private static int Apply(int pid, bool mute, ERole role, bool inspectOnly = false)
        {
            int touched = 0;
            object enumeratorObj = new MMDeviceEnumeratorComObject();
            var enumerator = (IMMDeviceEnumerator)enumeratorObj;
            try
            {
                IMMDevice device;
                int hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out device);
                if (hr != 0 || device == null) return 0;

                Guid iid = typeof(IAudioSessionManager2).GUID;
                IAudioSessionManager2 mgr;
                hr = device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgr);
                if (hr != 0 || mgr == null) return 0;
                IAudioSessionEnumerator sessions;
                hr = mgr.GetSessionEnumerator(out sessions);
                if (hr != 0 || sessions == null) return 0;

                int count;
                if (sessions.GetCount(out count) != 0) return 0;

                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctl;
                    if (sessions.GetSession(i, out ctl) != 0 || ctl == null) continue;

                    var ctl2 = ctl as IAudioSessionControl2;
                    if (ctl2 == null) continue;

                    uint spid;
                    if (ctl2.GetProcessId(out spid) != 0) continue;
                    if (spid != (uint)pid) continue;

                    var vol = ctl2 as ISimpleAudioVolume;
                    if (vol == null) continue;

                    Guid ctx = Guid.Empty;
                    if (inspectOnly)
                    {
                        bool m;
                        if (vol.GetMute(out m) == 0 && m) touched++;
                    }
                    else
                    {
                        if (vol.SetMute(mute, ref ctx) == 0) touched++;
                    }
                    Marshal.ReleaseComObject(ctl);
                }
                Marshal.ReleaseComObject(sessions);
                Marshal.ReleaseComObject(mgr);
            }
            finally
            {
                try { Marshal.ReleaseComObject(enumerator); } catch { }
            }
            return touched;
        }
    }
}
