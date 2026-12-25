using System;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SopA11yE2E
{
    /// <summary>
    /// 实机 E2E 驱动插件（仅测试用，不进发布包）。
    ///
    /// 设计约束（用户明确要求，见 SECURITY/纪律）：
    ///   · 绝不调用 SetForegroundWindow / SendInput / keybd_event / PostMessage，
    ///     也绝不改变用户当前的前台窗口；
    ///   · 全部「按键」都在游戏进程内伪造 —— 只替换 UnityEngine.Input 的读取；
    ///   · 不发声：语音走 nvdaControllerClient.dll 的静音桩，只写日志。
    ///
    /// 挂接方式：
    ///   在模组 Plugin.Update 的 prefix 里推进自己的状态机，这样本帧伪造的按键
    ///   一定在模组 Update 之前就位（与 Unity 脚本执行顺序无关）。
    /// </summary>
    [BepInPlugin(Guid, "SOP A11y E2E Driver", "0.0.1")]
    [BepInDependency(ModGuid)]
    public class E2ePlugin : BaseUnityPlugin
    {
        public const string Guid = "sop.a11y.e2e";
        public const string ModGuid = "sop.a11y.reader";

        internal static ManualLogSource Log;

        private Harmony _harmony;
        private Driver _driver;
        private PlaythroughDriver _playthrough;

        private void Awake()
        {
            Log = Logger;

            // 窗口拿不到焦点时 Unity 默认会暂停；游戏逻辑必须继续跑，
            // 否则「零焦点」就等于「零进展」。这是运行时属性，不需要改玩家设置。
            try { Application.runInBackground = true; } catch { }

            Paths.Init();
            SpeechLog.Init(Paths.SpeechLog);

            try
            {
                InstallPatches();
                Log.LogInfo("[E2E] 补丁就绪：Input 读取已被进程内替换；未调用任何 Win32 输入 API");
            }
            catch (Exception e)
            {
                Log.LogError("[E2E] 补丁安装失败：" + e);
                Paths.WriteCrash("patch-install", e.ToString());
            }

            string scenario = Environment.GetEnvironmentVariable("SOP_E2E_SCENARIO") ?? "smoke";
            if (scenario.Equals("playthrough", StringComparison.OrdinalIgnoreCase))
            {
                _playthrough = new PlaythroughDriver();
                Log.LogInfo("[E2E] PlaythroughDriver 启动（完整无障碍通关模式）；结果目录 " + Paths.OutDir);
            }
            else
            {
                _driver = new Driver();
                Log.LogInfo("[E2E] driver 启动；结果目录 " + Paths.OutDir);
            }
        }

        private void InstallPatches()
        {
            _harmony = new Harmony(Guid);

            // 1) 钩住模组 Update，保证伪造按键先于模组逻辑生效
            Assembly modAsm = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name == "SisterOtherParanoiaA11y") { modAsm = a; break; }
            }
            if (modAsm == null) throw new InvalidOperationException("找不到已加载的 SisterOtherParanoiaA11y 程序集");

            Type pluginType = modAsm.GetType("SisterOtherParanoiaA11y.Plugin");
            if (pluginType == null) throw new InvalidOperationException("找不到类型 SisterOtherParanoiaA11y.Plugin");
            MethodInfo update = pluginType.GetMethod("Update",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (update == null) throw new InvalidOperationException("找不到 Plugin.Update");
            _harmony.Patch(update,
                prefix: new HarmonyMethod(typeof(E2ePlugin).GetMethod(
                    nameof(BeforeModUpdate), BindingFlags.Static | BindingFlags.NonPublic)));

            // 2) 替换 UnityEngine.Input 的读取（唯一注入点）
            PatchInput(typeof(Input).GetMethod("GetKey", new[] { typeof(KeyCode) }),
                       nameof(GetKeyPrefix));
            PatchInput(typeof(Input).GetMethod("GetKeyDown", new[] { typeof(KeyCode) }),
                       nameof(GetKeyDownPrefix));
            PatchInput(typeof(Input).GetMethod("GetKeyUp", new[] { typeof(KeyCode) }),
                       nameof(GetKeyUpPrefix));
            PatchInput(typeof(Input).GetMethod("get_anyKeyDown"), nameof(AnyKeyDownPrefix));
            PatchInput(typeof(Input).GetMethod("get_anyKey"), nameof(AnyKeyPrefix));
        }

        private void PatchInput(MethodInfo target, string prefixName)
        {
            if (target == null) throw new InvalidOperationException("Input 方法不存在：" + prefixName);
            _harmony.Patch(target, prefix: new HarmonyMethod(typeof(E2ePlugin).GetMethod(
                prefixName, BindingFlags.Static | BindingFlags.NonPublic)));
        }

        // ==================== Harmony 入口 ====================

        private static void BeforeModUpdate()
        {
            try
            {
                var self = _instance;
                if (self != null)
                {
                    if (self._playthrough != null) self._playthrough.Tick();
                    else if (self._driver != null) self._driver.Tick();
                }
            }
            catch (Exception e)
            {
                Log.LogError("[E2E] Tick 异常：" + e);
                Paths.WriteCrash("tick", e.ToString());
            }
        }

        // Harmony 的 prefix 是静态的，需要自己记住实例
        private static E2ePlugin _instance;
        private void OnApplicationQuit()
        {
            try
            {
                if (_playthrough != null) _playthrough.WriteFinal();
                else if (_driver != null) _driver.WriteFinal();
            }
            catch { }
        }

        private void OnEnable() { _instance = this; }
        private void OnDisable() { if (_instance == this) _instance = null; }

        private static bool GetKeyPrefix(KeyCode key, ref bool __result)
        {
            __result = VInput.GetKey(key);
            return false;
        }

        private static bool GetKeyDownPrefix(KeyCode key, ref bool __result)
        {
            __result = VInput.GetKeyDown(key);
            return false;
        }

        private static bool GetKeyUpPrefix(KeyCode key, ref bool __result)
        {
            __result = VInput.GetKeyUp(key);
            return false;
        }

        private static bool AnyKeyDownPrefix(ref bool __result)
        {
            __result = VInput.AnyKeyDown;
            return false;
        }

        private static bool AnyKeyPrefix(ref bool __result)
        {
            __result = VInput.AnyKey;
            return false;
        }
    }

    /// <summary>
    /// 进程内虚拟输入。语义刻意贴近 Unity：
    ///   Request() 相当于「这一帧按下了这些键并保持按住」，
    ///   下一帧 Tick 开头 Release()，GetKey 立刻变回 false（真按键的抬起）。
    /// Down 只在 Request 的那一帧为真 —— 与 GetKeyDown 一致；
    /// 这样 KeyEdge 的「松开闩锁」语义可以原样生效。
    /// </summary>
    internal static class VInput
    {
        private static readonly System.Collections.Generic.HashSet<KeyCode> Held =
            new System.Collections.Generic.HashSet<KeyCode>();
        private static readonly System.Collections.Generic.HashSet<KeyCode> Down =
            new System.Collections.Generic.HashSet<KeyCode>();
        private static readonly System.Collections.Generic.HashSet<KeyCode> Up =
            new System.Collections.Generic.HashSet<KeyCode>();
        private static int _requestFrame = -1;
        private static int _releaseFrame = -1;

        public static void Request(params KeyCode[] keys)
        {
            Held.Clear();
            Down.Clear();
            Up.Clear();
            int f = Time.frameCount;
            for (int i = 0; i < keys.Length; i++)
            {
                if (keys[i] == KeyCode.None) continue;
                Held.Add(keys[i]);
                Down.Add(keys[i]);
            }
            _requestFrame = f;
        }

        public static void Release()
        {
            if (Held.Count > 0)
            {
                Up.Clear();
                foreach (var k in Held) Up.Add(k);
                _releaseFrame = Time.frameCount;
            }
            Held.Clear();
            Down.Clear();
        }

        public static bool GetKey(KeyCode k) { return Held.Contains(k); }

        public static bool GetKeyDown(KeyCode k)
        {
            return Held.Contains(k) && Down.Contains(k) && _requestFrame == Time.frameCount;
        }

        public static bool GetKeyUp(KeyCode k)
        {
            return !Held.Contains(k) && Up.Contains(k) && _releaseFrame == Time.frameCount;
        }

        public static bool AnyKeyDown { get { return _requestFrame == Time.frameCount && Down.Count > 0; } }

        public static bool AnyKey { get { return Held.Count > 0; } }
    }

    /// <summary>运行目录与结果文件路径。</summary>
    internal static class Paths
    {
        public static string OutDir;
        public static string SpeechLog;
        public static string DriverLog;
        public static string ResultJson;

        public static void Init()
        {
            OutDir = Environment.GetEnvironmentVariable("SOP_E2E_OUT");
            if (string.IsNullOrEmpty(OutDir)) OutDir = ReadSidecar("sop_e2e_out_path.txt");
            if (string.IsNullOrEmpty(OutDir))
                OutDir = Path.Combine(Path.GetTempPath(), "sop-e2e", "default");

            SpeechLog = Environment.GetEnvironmentVariable("SOP_E2E_SPEECH_LOG");
            if (string.IsNullOrEmpty(SpeechLog)) SpeechLog = ReadSidecar("sop_e2e_speech_path.txt");
            if (string.IsNullOrEmpty(SpeechLog)) SpeechLog = Path.Combine(OutDir, "speech.log");

            try { Directory.CreateDirectory(OutDir); } catch { }
            DriverLog = Path.Combine(OutDir, "driver.log");
            ResultJson = Path.Combine(OutDir, "result.json");
        }

        private static string ReadSidecar(string name)
        {
            try
            {
                string p = Path.Combine(Path.GetTempPath(), name);
                if (!File.Exists(p)) return null;
                return File.ReadAllText(p, Encoding.Unicode).Trim().TrimEnd('\uFEFF');
            }
            catch { return null; }
        }

        public static void Log(string line)
        {
            try
            {
                File.AppendAllText(DriverLog,
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine, Enc.Utf8);
            }
            catch { }
            try { E2ePlugin.Log.LogInfo("[E2E] " + line); } catch { }
        }

        public static void WriteCrash(string where, string text)
        {
            try
            {
                File.AppendAllText(Path.Combine(OutDir, "crash-" + where + ".txt"),
                    text + Environment.NewLine, Enc.Utf8);
            }
            catch { }
        }
    }

    internal static class Enc
    {
        public static readonly Encoding Utf8 = new UTF8Encoding(false);
    }
}
