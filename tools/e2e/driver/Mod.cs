using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace SopA11yE2E
{
    /// <summary>语音桩日志里的一行。</summary>
    internal sealed class SpeechRecord
    {
        public long Tick;
        public string Kind = "";
        public string Text = "";
        public override string ToString() { return Kind + " | " + Text; }
    }

    /// <summary>
    /// 读语音桩写的日志文件（`tick \t KIND \t text`，见 tools/e2e/nvda_stub.c）。
    /// 桩和本插件在同一个进程里，文件用 FileShare.ReadWrite 打开即可实时读到。
    /// </summary>
    internal static class SpeechLog
    {
        private static readonly List<SpeechRecord> All = new List<SpeechRecord>();
        private static string _path;
        private static long _pos;
        private static string _tail = "";

        public static int Count { get { return All.Count; } }
        public static IList<SpeechRecord> Records { get { return All; } }

        public static void Init(string path) { _path = path; }

        /// <summary>读出上次之后新增的行。</summary>
        public static List<SpeechRecord> ReadNew()
        {
            var list = new List<SpeechRecord>();
            if (string.IsNullOrEmpty(_path)) return list;
            try
            {
                if (!File.Exists(_path)) return list;
                using (var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length <= _pos) return list;
                    fs.Seek(_pos, SeekOrigin.Begin);
                    var buf = new byte[fs.Length - _pos];
                    int read = fs.Read(buf, 0, buf.Length);
                    _pos = fs.Position;
                    if (read <= 0) return list;

                    string txt = _tail + Enc.Utf8.GetString(buf, 0, read);
                    string[] parts = txt.Split('\n');
                    _tail = parts[parts.Length - 1];
                    for (int i = 0; i < parts.Length - 1; i++)
                    {
                        string line = parts[i].TrimEnd('\r');
                        if (line.Length == 0) continue;
                        string[] cols = line.Split('\t');
                        var rec = new SpeechRecord();
                        if (cols.Length > 0) long.TryParse(cols[0], out rec.Tick);
                        if (cols.Length > 1) rec.Kind = cols[1];
                        if (cols.Length > 2) rec.Text = Unescape(string.Join("\t", cols, 2, cols.Length - 2));
                        All.Add(rec);
                        list.Add(rec);
                    }
                }
            }
            catch (IOException) { }
            catch (Exception e) { Paths.WriteCrash("speech-read", e.ToString()); }
            return list;
        }

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    if (n == 'n') { sb.Append('\n'); i++; continue; }
                    if (n == 'r') { sb.Append('\r'); i++; continue; }
                    if (n == 't') { sb.Append('\t'); i++; continue; }
                    if (n == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }

    /// <summary>模组内部状态（全部走反射：驱动是测试插件，不跟模组编译期绑定）。</summary>
    internal static class Mod
    {
        private static Assembly _asm;

        public static Assembly Asm
        {
            get
            {
                if (_asm == null)
                {
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (a.GetName().Name == "SisterOtherParanoiaA11y") { _asm = a; break; }
                    }
                }
                return _asm;
            }
        }

        public static Type Type(string n) { return Asm == null ? null : Asm.GetType(n); }

        private static object Call(Type t, string method, params object[] args)
        {
            if (t == null) return null;
            var m = t.GetMethod(method, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            return m == null ? null : m.Invoke(null, args);
        }

        public static bool NativeFocusActive()
        {
            var t = Type("SisterOtherParanoiaA11y.NativeFocus");
            if (t == null) return false;
            var p = t.GetProperty("IsActive", BindingFlags.Static | BindingFlags.Public);
            return p != null && Convert.ToBoolean(p.GetValue(null));
        }

        public static string NativeFocusUiName()
        {
            var t = Type("SisterOtherParanoiaA11y.NativeFocus");
            if (t == null) return "";
            var p = t.GetProperty("ActiveUiName", BindingFlags.Static | BindingFlags.Public);
            return p == null ? "" : (p.GetValue(null) as string ?? "");
        }

        public static int NativeFocusItemCount()
        {
            var t = Type("SisterOtherParanoiaA11y.NativeFocus");
            if (t == null) return 0;
            var p = t.GetProperty("ItemCount", BindingFlags.Static | BindingFlags.Public);
            return p == null ? 0 : Convert.ToInt32(p.GetValue(null));
        }

        public static bool UiNavActive()
        {
            var t = Type("SisterOtherParanoiaA11y.UiNav");
            if (t == null) return false;
            var p = t.GetProperty("Active", BindingFlags.Static | BindingFlags.Public);
            return p != null && Convert.ToBoolean(p.GetValue(null));
        }

        public static void UiNavToggle()
        {
            Call(Type("SisterOtherParanoiaA11y.UiNav"), "Toggle");
        }

        /// <summary>当前原生焦点（优先）或 UiNav 选中项的 GameObject 名。</summary>
        public static string CurrentItemName()
        {
            var nt = Type("SisterOtherParanoiaA11y.NativeFocus");
            if (nt != null)
            {
                var np = nt.GetProperty("CurrentItem", BindingFlags.Static | BindingFlags.Public);
                var nsel = np == null ? null : np.GetValue(null) as UnityEngine.Component;
                if (nsel != null) return nsel.gameObject.name;
            }
            var t = Type("SisterOtherParanoiaA11y.UiNav");
            object sel = Call(t, "CurrentItem");
            if (sel == null) return "";
            var comp = sel as UnityEngine.Component;
            if (comp == null) return "";
            return comp.gameObject.name;
        }

        public static string CurrentItemLabel()
        {
            var t = Type("SisterOtherParanoiaA11y.UiNav");
            object sel = Call(t, "CurrentItem");
            if (sel == null) return "";
            var comp = sel as UnityEngine.Component;
            if (comp == null) return "";
            // 取第一个 Text / TextMeshPro 子组件的文字，只用于日志（判据仍用对象名）。
            // 走反射是为了不依赖 UnityEngine.UI / TextMeshPro 程序集。
            try
            {
                var comps = comp.GetComponentsInChildren<UnityEngine.Component>(true);
                if (comps != null)
                {
                    for (int i = 0; i < comps.Length; i++)
                    {
                        var c = comps[i];
                        if (c == null) continue;
                        string tn = c.GetType().Name;
                        if (tn == "Text" || tn == "TextMeshProUGUI" || tn == "TMP_Text")
                        {
                            var p = c.GetType().GetProperty("text",
                                BindingFlags.Instance | BindingFlags.Public);
                            if (p != null)
                            {
                                var v = p.GetValue(c) as string;
                                if (!string.IsNullOrEmpty(v)) return v;
                            }
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        public static int ChoicesCount()
        {
            var t = Type("SisterOtherParanoiaA11y.Choices");
            if (t == null) return 0;
            var f = t.GetField("_items", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) return 0;
            var list = f.GetValue(null) as System.Collections.IList;
            return list == null ? 0 : list.Count;
        }

        public static bool HotspotsWaiting()
        {
            var t = Type("SisterOtherParanoiaA11y.Hotspots");
            if (t == null) return false;
            var p = t.GetProperty("IsWaiting", BindingFlags.Static | BindingFlags.Public);
            return p != null && Convert.ToBoolean(p.GetValue(null));
        }

        public static bool InWorldHasEntries()
        {
            var t = Type("SisterOtherParanoiaA11y.InWorld");
            if (t == null) return false;
            var p = t.GetProperty("HasEntries", BindingFlags.Static | BindingFlags.Public);
            return p != null && Convert.ToBoolean(p.GetValue(null));
        }

        public static bool CurrentItemIsInputField()
        {
            var nt = Type("SisterOtherParanoiaA11y.NativeFocus");
            if (nt != null)
            {
                var np = nt.GetProperty("CurrentItem", BindingFlags.Static | BindingFlags.Public);
                object nsel = np == null ? null : np.GetValue(null);
                if (nsel != null)
                    return nsel.GetType().Name.IndexOf("InputField", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            var t = Type("SisterOtherParanoiaA11y.UiNav");
            object sel = Call(t, "CurrentItem");
            if (sel == null) return false;
            string tn = sel.GetType().Name;
            return tn.IndexOf("InputField", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool SetCurrentInputText(string text)
        {
            try
            {
                object sel = null;
                var nt = Type("SisterOtherParanoiaA11y.NativeFocus");
                if (nt != null)
                {
                    var np = nt.GetProperty("CurrentItem", BindingFlags.Static | BindingFlags.Public);
                    sel = np == null ? null : np.GetValue(null);
                }
                if (sel == null)
                {
                    var t = Type("SisterOtherParanoiaA11y.UiNav");
                    sel = Call(t, "CurrentItem");
                }
                if (sel == null) return false;
                var p = sel.GetType().GetProperty("text", BindingFlags.Instance | BindingFlags.Public);
                if (p == null || !p.CanWrite) return false;
                p.SetValue(sel, text);
                return true;
            }
            catch { return false; }
        }

        public static string CurrentItemGroupRootName()
        {
            try
            {
                var t = Type("SisterOtherParanoiaA11y.UiNav");
                var gf = t.GetField("Groups", BindingFlags.Static | BindingFlags.NonPublic);
                var gi = t.GetField("_groupIndex", BindingFlags.Static | BindingFlags.NonPublic);
                if (gf == null || gi == null) return "";
                var list = gf.GetValue(null) as System.Collections.IList;
                int idx = Convert.ToInt32(gi.GetValue(null));
                if (list == null || idx < 0 || idx >= list.Count) return "";
                object g = list[idx];
                var rf = g.GetType().GetField("Root", BindingFlags.Instance | BindingFlags.Public);
                var root = rf == null ? null : rf.GetValue(g) as UnityEngine.Transform;
                if (root == null) return "";
                var sb = new System.Text.StringBuilder();
                for (var cur = root; cur != null; cur = cur.parent)
                {
                    if (sb.Length > 0) sb.Insert(0, '/');
                    sb.Insert(0, cur.gameObject.name);
                }
                return sb.ToString();
            }
            catch { return ""; }
        }

        public static int CurrentGroupItemCount()
        {
            try
            {
                var t = Type("SisterOtherParanoiaA11y.UiNav");
                var gf = t.GetField("Groups", BindingFlags.Static | BindingFlags.NonPublic);
                var gi = t.GetField("_groupIndex", BindingFlags.Static | BindingFlags.NonPublic);
                if (gf == null || gi == null) return 0;
                var list = gf.GetValue(null) as System.Collections.IList;
                int idx = Convert.ToInt32(gi.GetValue(null));
                if (list == null || idx < 0 || idx >= list.Count) return 0;
                object g = list[idx];
                var itf = g.GetType().GetField("Items", BindingFlags.Instance | BindingFlags.Public);
                var items = itf == null ? null : itf.GetValue(g) as System.Collections.IList;
                return items == null ? 0 : items.Count;
            }
            catch { return 0; }
        }

        public static int GroupCount()
        {
            try
            {
                var t = Type("SisterOtherParanoiaA11y.UiNav");
                var gf = t.GetField("Groups", BindingFlags.Static | BindingFlags.NonPublic);
                if (gf == null) return 0;
                var list = gf.GetValue(null) as System.Collections.IList;
                return list == null ? 0 : list.Count;
            }
            catch { return 0; }
        }

        public static string CurrentScriptPath()
        {
            try
            {
                var spType = FindType("Naninovel.IScriptPlayer");
                object sp = spType == null ? null : Nano.Service(spType);
                if (sp == null) return "";
                var p = spType.GetProperty("PlayedScript");
                object sc = p == null ? null : p.GetValue(sp);
                if (sc == null) return "";
                var pathP = sc.GetType().GetProperty("Path");
                string path = pathP == null ? null : pathP.GetValue(sc) as string;
                if (!string.IsNullOrEmpty(path)) return path;
                var nameP = sc.GetType().GetProperty("Name");
                return nameP == null ? "" : (nameP.GetValue(sc) as string ?? "");
            }
            catch { return ""; }
        }

        public static bool IsScriptPlaying()
        {
            try
            {
                var spType = FindType("Naninovel.IScriptPlayer");
                object sp = spType == null ? null : Nano.Service(spType);
                if (sp == null) return false;
                var p = spType.GetProperty("Playing");
                return p != null && Convert.ToBoolean(p.GetValue(sp));
            }
            catch { return false; }
        }

        public static int HotspotsCount()
        {
            var t = Type("SisterOtherParanoiaA11y.Hotspots");
            if (t == null) return 0;
            var f = t.GetField("_pendingIds", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) return 0;
            var list = f.GetValue(null) as System.Collections.IList;
            return list == null ? 0 : list.Count;
        }

        public static int InWorldCount()
        {
            var t = Type("SisterOtherParanoiaA11y.InWorld");
            if (t == null) return 0;
            var f = t.GetField("_entries", BindingFlags.Static | BindingFlags.NonPublic);
            if (f == null) return 0;
            var list = f.GetValue(null) as System.Collections.IList;
            return list == null ? 0 : list.Count;
        }

        public static string QuitConfigInfo()
        {
            Type host = Type("SisterOtherParanoiaA11y.A11yHost");
            string One(string field)
            {
                try
                {
                    var f = host == null ? null : host.GetField(field, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    object entry = f == null ? null : f.GetValue(null);
                    if (entry == null) return "null";
                    var vp = entry.GetType().GetProperty("Value");
                    if (vp == null) return "?";
                    object v = vp.GetValue(entry, null);
                    return v == null ? "null" : ("[" + v + "]");
                }
                catch (Exception ex) { return "err:" + ex.GetType().Name; }
            }
            return "confirm=" + One("CfgQuitConfirm") + "; names=" + One("CfgQuitNames") + "; host=" + (host == null ? "missing" : "ok");
        }

        /// <summary>
        /// 选项面板快照：默认 handler id、当前 actor 的 GameObject 名与面板名。
        /// 本作的 @choice 面板有三种预制体（ChatReply / ButtonArea / ButtonList），
        /// 记录实际用的是哪一种，供文档与盲测对照。
        /// </summary>
        public static string ChoiceHandlerInfo()
        {
            try
            {
                var mgrType = FindType("Naninovel.IChoiceHandlerManager");
                object mgr = mgrType == null ? null : Nano.Service(mgrType);
                if (mgr == null) return "manager=null";

                string def = "?";
                var cfgP = mgr.GetType().GetProperty("Configuration");
                object cfg = cfgP == null ? null : cfgP.GetValue(mgr);
                var idP = cfg == null ? null : cfg.GetType().GetProperty("DefaultHandlerId");
                if (idP != null) def = Convert.ToString(idP.GetValue(cfg));

                string actors = "";
                // Actors 是 IActorManager 接口成员（可能是显式实现），具体类型上 GetProperty 拿不到，
                // 这里沿接口链找。
                System.Reflection.PropertyInfo actorsP = null;
                var mgrT = mgr.GetType();
                actorsP = mgrT.GetProperty("Actors", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                if (actorsP == null)
                {
                    foreach (var it in mgrT.GetInterfaces())
                    {
                        actorsP = it.GetProperty("Actors", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
                        if (actorsP != null) break;
                    }
                }
                var list = actorsP == null ? null : actorsP.GetValue(mgr) as System.Collections.IEnumerable;
                if (list != null)
                {
                    foreach (var a in list)
                    {
                        if (a == null) continue;
                        var gp = a.GetType().GetProperty("GameObject");
                        var go = gp == null ? null : gp.GetValue(a) as UnityEngine.GameObject;
                        string panel = "";
                        var hp = a.GetType().GetProperty("HandlerPanel");
                        if (hp != null)
                        {
                            var pc = hp.GetValue(a) as UnityEngine.Component;
                            if (pc != null) panel = pc.gameObject.name;
                        }
                        actors += (actors.Length > 0 ? "|" : "") +
                                  (go == null ? "?" : go.name) + "/" + panel;
                    }
                }
                return "default=" + def + "; actors=" + actors;
            }
            catch (Exception e) { return "err:" + e.GetType().Name; }
        }

        /// <summary>注入一段临时 Naninovel 脚本并播放（用于在真实引擎里触发选项等场景）。</summary>
        public static bool PlayTransient(string name, string text)
        {
            try
            {
                var spType = FindType("Naninovel.IScriptPlayer");
                if (spType == null) return false;
                object sp = Nano.Service(spType);
                if (sp == null) return false;

                // Naninovel 的临时脚本入口是扩展方法 ScriptPlayerExtensions.PlayTransient(
                //   IScriptPlayer, string scriptName, string scriptText, AsyncToken token)
                var ext = FindType("Naninovel.ScriptPlayerExtensions");
                var tokenType = FindType("Naninovel.AsyncToken");
                if (ext == null || tokenType == null) return false;
                MethodInfo playTransient = null;
                foreach (var m in ext.GetMethods(BindingFlags.Static | BindingFlags.Public))
                {
                    if (m.Name == "PlayTransient" && m.GetParameters().Length == 4) { playTransient = m; break; }
                }
                if (playTransient == null) return false;
                object token = Activator.CreateInstance(tokenType,
                    new object[] { System.Threading.CancellationToken.None, false });
                playTransient.Invoke(null, new object[] { sp, name, text, token });
                return true;
            }
            catch (Exception e)
            {
                var inner = e.InnerException ?? e;
                Paths.Log("[E2E] PlayTransient 失败：" + inner.GetType().Name + ": " + inner.Message);
                return false;
            }
        }

        private static Type FindType(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }
        public static bool Attached()
        {
            var t = Type("SisterOtherParanoiaA11y.Choices");
            if (t == null) return false;
            var f = t.GetField("_attached", BindingFlags.Static | BindingFlags.NonPublic);
            return f != null && f.GetValue(null) is bool b && b;
        }
        /// <summary>
        /// 直接调用模组 Hotspots.OnCommandExecutionStart，验证「等待场景点击」播报链路。
        /// 反射构造一个 WaitClick 命令实例（TargetIds 用 StringListParameter 的隐式转换），
        /// 不依赖引擎真的执行 @waitClick。
        /// </summary>
        public static bool HotspotHook(string id)
        {
            var hs = Type("SisterOtherParanoiaA11y.Hotspots");
            if (hs == null) return false;
            var hook = hs.GetMethod("OnCommandExecutionStart", BindingFlags.Static | BindingFlags.NonPublic);
            if (hook == null) return false;
            var prm = hook.GetParameters();
            if (prm.Length != 1) return false;
            // 形参类型是 Naninovel.Command（抽象），要自己找具体的 WaitClick 类型再实例化。
            Type waitType = null;
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (waitType != null) break;
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch { continue; }
                if (types == null) continue;
                for (int i = 0; i < types.Length; i++)
                {
                    var tt = types[i];
                    if (tt != null && tt.Name == "WaitClick" && tt.FullName.IndexOf("CustomCommands", StringComparison.Ordinal) >= 0)
                    {
                        waitType = tt;
                        break;
                    }
                }
            }
            if (waitType == null) waitType = prm[0].ParameterType;
            try
            {
                object wait = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(waitType);
                var f = waitType.GetField("TargetIds", BindingFlags.Public | BindingFlags.Instance);
                if (f == null) return false;
                Type listParamType = f.FieldType;
                var conv = listParamType.GetMethod("op_Implicit", BindingFlags.Public | BindingFlags.Static,
                    null, new[] { typeof(List<string>) }, null);
                if (conv == null) return false;
                object param = conv.Invoke(null, new object[] { new List<string> { id } });
                f.SetValue(wait, param);
                hook.Invoke(null, new[] { wait });
                return true;
            }
            catch (Exception e)
            {
                Paths.Log("[E2E] HotspotHook 失败：" + e.Message);
                return false;
            }
        }
    }

    /// <summary>Naninovel 引擎入口（反射访问，避免编译期依赖游戏程序集）。</summary>
    internal static class Nano
    {
        private static Type _engine;
        private static Type _inputMgrType;
        private static Type _samplerType;
        private static bool _wm;

        private static Type Find(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = a.GetType(fullName, false);
                if (t != null) return t;
            }
            return null;
        }

        public static Type EngineType
        {
            get
            {
                if (_engine == null)
                {
                    _engine = Find("Naninovel.Engine");
                    if (_engine == null) _engine = Type.GetType("Naninovel.Engine, Elringus.Naninovel.Runtime");
                }
                return _engine;
            }
        }

        public static bool Initialized
        {
            get
            {
                var t = EngineType;
                if (t == null) return false;
                var p = t.GetProperty("Initialized", BindingFlags.Static | BindingFlags.Public);
                return p != null && Convert.ToBoolean(p.GetValue(null));
            }
        }

        public static object Service(Type serviceType)
        {
            var t = EngineType;
            if (t == null || serviceType == null) return null;
            var m = t.GetMethod("GetService", BindingFlags.Static | BindingFlags.Public, null,
                new[] { typeof(Type) }, null);
            if (m == null) return null;
            try { return m.Invoke(null, new object[] { serviceType }); }
            catch (Exception e) { if (!_wm) { _wm = true; Paths.Log("[E2E] GetService 失败：" + e.Message); } return null; }
        }

        public static Type InputManagerType
        {
            get
            {
                if (_inputMgrType == null) _inputMgrType = Find("Naninovel.IInputManager");
                return _inputMgrType;
            }
        }

        /// <summary>进程内点一下「继续 / 推进剧情」（= Naninovel 的 Continue 输入）。</summary>
        public static bool Continue()
        {
            var imType = InputManagerType;
            if (imType == null) return false;
            object im = Service(imType);
            if (im == null) return false;
            try
            {
                var getSampler = imType.GetMethod("GetSampler", new[] { typeof(string) });
                if (getSampler == null) return false;
                if (_samplerType == null) _samplerType = getSampler.ReturnType;
                object sampler = getSampler.Invoke(im, new object[] { "Continue" });
                if (sampler == null) return false;
                var act = _samplerType.GetMethod("Activate", new[] { typeof(float) });
                if (act == null) return false;
                act.Invoke(sampler, new object[] { 1f });
                return true;
            }
            catch (Exception e)
            {
                if (!_wm) { _wm = true; Paths.Log("[E2E] Continue 失败：" + e.Message); }
                return false;
            }
        }

        public static bool ProcessInput
        {
            get
            {
                var imType = InputManagerType;
                if (imType == null) return true;
                object im = Service(imType);
                var p = imType.GetProperty("ProcessInput");
                if (im == null || p == null) return true;
                try { return Convert.ToBoolean(p.GetValue(im)); } catch { return true; }
            }
        }
    }
}
