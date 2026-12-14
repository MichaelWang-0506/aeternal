using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Aeternal.EditorTools
{
    /// <summary>
    /// Lets an MCP client (tools/unity-mcp/server.py, registered in .mcp.json) drive this editor:
    /// a JSON-over-HTTP listener on 127.0.0.1 whose commands run on the editor's main thread.
    /// Starts with the editor and after every script reload; the port and a per-session token
    /// are written to Library/McpBridge.json, and requests without the token are refused.
    /// Off in batch mode unless the environment has UNITY_MCP_BRIDGE=1.
    /// <example><code>POST http://127.0.0.1:17890/  (header X-Unity-Token)
    /// {"command":"hierarchy","args":{"depth":2}}  ->  {"ok":true,"result":"..."}</code></example>
    /// </summary>
    [InitializeOnLoad]
    public static class McpBridge
    {
        const int FirstPort = 17890, PortTries = 20;
        const string InfoPath = "Library/McpBridge.json";
        const string TokenKey = "McpBridge.token", PortKey = "McpBridge.port", LogKey = "McpBridge.logs";
        const int MaxLogs = 500, MaxHierarchyLines = 600, MaxArrayItems = 20;
        const double PollSeconds = 5;

        class Pending
        {
            public HttpListenerContext context;
            public string body;
            /// <summary>Called every editor tick until it returns a result; must return one once its argument (timed out) is true.</summary>
            public Func<bool, object> poll;
            public double deadline;
        }

        class LogLine { public string time, type, message, stack; }

        static HttpListener listener;
        static string token;
        static int port;
        static readonly ConcurrentQueue<Pending> queue = new ConcurrentQueue<Pending>();
        static readonly List<Pending> waiting = new List<Pending>();
        static readonly List<LogLine> logs = new List<LogLine>();
        static readonly List<string> compileErrors = new List<string>();

        static McpBridge()
        {
            if (Application.isBatchMode && Environment.GetEnvironmentVariable("UNITY_MCP_BRIDGE") != "1") return;
            RestoreLogs();
            Application.logMessageReceivedThreaded += OnLog;
            CompilationPipeline.compilationStarted += _ => { lock (compileErrors) compileErrors.Clear(); };
            CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
            AssemblyReloadEvents.beforeAssemblyReload += () => { SaveLogs(); Stop("Unity is reloading scripts; retry in a few seconds."); };
            EditorApplication.quitting += () => Stop("Unity is quitting.");
            EditorApplication.update += Pump;
            Start();
        }

        [MenuItem("Tools/MCP Bridge/Status")]
        static void Status()
        {
            UnityEngine.Debug.Log(listener != null && listener.IsListening
                ? $"MCP bridge listening on 127.0.0.1:{port} (details in {InfoPath})."
                : "MCP bridge is not running. Use Tools > MCP Bridge > Restart.");
        }

        [MenuItem("Tools/MCP Bridge/Restart")]
        static void Restart()
        {
            Stop("The bridge was restarted.");
            Start();
            Status();
        }

        // ---------------------------------------------------------------- listener

        static void Start()
        {
            token = SessionState.GetString(TokenKey, "");
            if (token.Length == 0)
            {
                token = Guid.NewGuid().ToString("N");
                SessionState.SetString(TokenKey, token);
            }
            int preferred = SessionState.GetInt(PortKey, FirstPort);
            for (int i = 0; i < PortTries; i++)
            {
                int candidate = i == 0 ? preferred : FirstPort + i - 1;
                var l = new HttpListener();
                l.Prefixes.Add($"http://127.0.0.1:{candidate}/");
                try { l.Start(); }
                catch (Exception) { l.Close(); continue; }
                listener = l;
                port = candidate;
                break;
            }
            if (listener == null)
            {
                UnityEngine.Debug.LogWarning($"MCP bridge: no free port from {FirstPort} to {FirstPort + PortTries - 1}.");
                return;
            }
            SessionState.SetInt(PortKey, port);
            File.WriteAllText(InfoPath, Json.Write(new Dictionary<string, object>
            {
                ["port"] = port,
                ["token"] = token,
                ["pid"] = System.Diagnostics.Process.GetCurrentProcess().Id,
                ["project"] = Path.GetDirectoryName(Application.dataPath),
            }));
            listener.BeginGetContext(OnContext, listener);
        }

        static void Stop(string reason)
        {
            foreach (var p in waiting) Reply(p.context, 503, Error(reason));
            waiting.Clear();
            while (queue.TryDequeue(out var p)) Reply(p.context, 503, Error(reason));
            if (listener == null) return;
            try { listener.Close(); } catch (Exception) { }
            listener = null;
        }

        /// <summary>Thread pool: checks the token, reads the body and hands the request to the main thread.</summary>
        static void OnContext(IAsyncResult ar)
        {
            var l = (HttpListener)ar.AsyncState;
            HttpListenerContext ctx;
            try { ctx = l.EndGetContext(ar); }
            catch (Exception) { return; }   // listener closed
            try { l.BeginGetContext(OnContext, l); } catch (Exception) { }
            try
            {
                if (ctx.Request.Headers["X-Unity-Token"] != token)
                {
                    Reply(ctx, 403, Error("Wrong or missing X-Unity-Token."));
                    return;
                }
                string body;
                using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8)) body = reader.ReadToEnd();
                queue.Enqueue(new Pending { context = ctx, body = body });
            }
            catch (Exception e) { Reply(ctx, 500, Error(e.Message)); }
        }

        /// <summary>Main thread, every editor tick: runs queued commands and polls the ones still waiting.</summary>
        static void Pump()
        {
            while (queue.TryDequeue(out var p))
            {
                object result;
                try
                {
                    var request = Json.Parse(p.body) as Dictionary<string, object>;
                    if (request == null) throw new Exception("The body must be a JSON object.");
                    var args = (request.TryGetValue("args", out var a) ? a as Dictionary<string, object> : null)
                               ?? new Dictionary<string, object>();
                    result = Run(Str(request, "command", ""), args);
                }
                catch (Exception e) { Fail(p, e); continue; }
                if (result is Func<bool, object> poll)
                {
                    p.poll = poll;
                    p.deadline = EditorApplication.timeSinceStartup + PollSeconds;
                    waiting.Add(p);
                }
                else Succeed(p, result);
            }
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                var p = waiting[i];
                try
                {
                    var result = p.poll(EditorApplication.timeSinceStartup > p.deadline);
                    if (result == null) continue;
                    waiting.RemoveAt(i);
                    Succeed(p, result);
                }
                catch (Exception e)
                {
                    waiting.RemoveAt(i);
                    Fail(p, e);
                }
            }
        }

        static void Succeed(Pending p, object result) =>
            Reply(p.context, 200, Json.Write(new Dictionary<string, object> { ["ok"] = true, ["result"] = result }));

        static void Fail(Pending p, Exception e)
        {
            if (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
            Reply(p.context, 200, Error($"{e.GetType().Name}: {e.Message}"));
        }

        static string Error(string message) =>
            Json.Write(new Dictionary<string, object> { ["ok"] = false, ["error"] = message });

        static void Reply(HttpListenerContext ctx, int status, string json)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(json);
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }
            catch (Exception) { }   // the client went away
        }

        // ---------------------------------------------------------------- commands

        static object Run(string command, Dictionary<string, object> a)
        {
            switch (command)
            {
                case "state": return State();
                case "console": return ConsoleLines(a);
                case "refresh": return Refresh(a);
                case "play": return Play(a);
                case "hierarchy": return Hierarchy(a);
                case "inspect": return Inspect(a);
                case "set_property": return SetProperty(a);
                case "edit_object": return EditObject(a);
                case "menu": return Menu(a);
                case "open_scene": return OpenScene(a);
                case "save": return Save();
                case "find_assets": return FindAssets(a);
                case "screenshot": return Screenshot(a);
                case "invoke": return Invoke(a);
                default: throw new Exception($"Unknown command '{command}'.");
            }
        }

        static object State()
        {
            var scenes = new List<object>();
            var active = SceneManager.GetActiveScene();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                scenes.Add(new Dictionary<string, object>
                {
                    ["name"] = s.name, ["path"] = s.path, ["dirty"] = s.isDirty, ["active"] = s == active,
                });
            }
            int errors;
            lock (compileErrors) errors = compileErrors.Count;
            return new Dictionary<string, object>
            {
                ["unityVersion"] = Application.unityVersion,
                ["project"] = Path.GetDirectoryName(Application.dataPath),
                ["isPlaying"] = EditorApplication.isPlaying,
                ["isPaused"] = EditorApplication.isPaused,
                ["isCompiling"] = EditorApplication.isCompiling,
                ["isUpdating"] = EditorApplication.isUpdating,
                ["compileErrors"] = errors,
                ["scenes"] = scenes,
                ["selection"] = Selection.activeObject != null ? Reference(Selection.activeObject) : null,
            };
        }

        static object ConsoleLines(Dictionary<string, object> a)
        {
            int count = Int(a, "count", 50);
            string type = Str(a, "type", "all").ToLowerInvariant();
            string contains = Str(a, "contains", null);
            bool stack = Bool(a, "stack", false);
            var entries = new List<object>();
            int total;
            lock (logs)
            {
                total = logs.Count;
                for (int i = logs.Count - 1; i >= 0 && entries.Count < count; i--)
                {
                    var line = logs[i];
                    bool isError = line.type == "error" || line.type == "exception" || line.type == "assert";
                    if (type == "error" && !isError) continue;
                    if (type == "warning" && !(isError || line.type == "warning")) continue;
                    if (contains != null && line.message.IndexOf(contains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var entry = new Dictionary<string, object> { ["time"] = line.time, ["type"] = line.type, ["message"] = line.message };
                    if (stack && !string.IsNullOrEmpty(line.stack)) entry["stack"] = line.stack;
                    entries.Add(entry);
                }
                if (Bool(a, "clear", false)) logs.Clear();
            }
            entries.Reverse();
            List<object> errors;
            lock (compileErrors) errors = compileErrors.Cast<object>().ToList();
            return new Dictionary<string, object> { ["compileErrors"] = errors, ["captured"] = total, ["entries"] = entries };
        }

        static object Refresh(Dictionary<string, object> a)
        {
            AssetDatabase.Refresh();
            if (Bool(a, "forceRecompile", false)) CompilationPipeline.RequestScriptCompilation();
            return State();
        }

        static object Play(Dictionary<string, object> a)
        {
            switch (Str(a, "action", "play"))
            {
                case "play": EditorApplication.isPlaying = true; break;
                case "stop": EditorApplication.isPlaying = false; break;
                case "pause": EditorApplication.isPaused = true; break;
                case "resume": EditorApplication.isPaused = false; break;
                case "step": EditorApplication.Step(); break;
                default: throw new Exception("action must be play, stop, pause, resume or step.");
            }
            return "Requested. Play mode changes take effect over the next frames: check unity_state.";
        }

        static object Hierarchy(Dictionary<string, object> a)
        {
            int depth = Int(a, "depth", 3);
            bool components = Bool(a, "components", true);
            bool inactive = Bool(a, "includeInactive", true);
            var sb = new StringBuilder();
            int lines = 0;

            void Walk(Transform t, int level)
            {
                if (!inactive && !t.gameObject.activeInHierarchy) return;
                if (++lines > MaxHierarchyLines) return;
                sb.Append(' ', level * 2).Append(t.name).Append(" [").Append(t.gameObject.GetInstanceID()).Append(']');
                if (!t.gameObject.activeSelf) sb.Append(" (inactive)");
                if (components)
                {
                    var names = t.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c => c.GetType().Name).ToArray();
                    if (names.Length > 0) sb.Append(" : ").Append(string.Join(", ", names));
                }
                if (level >= depth && t.childCount > 0) sb.Append($" (+{t.childCount} children)");
                sb.Append('\n');
                if (level < depth) foreach (Transform child in t) Walk(child, level + 1);
            }

            string root = Str(a, "root", null);
            if (root != null) Walk(GameObjectOf(Resolve(root)).transform, 0);
            else
            {
                foreach (var scene in LoadedScenes())
                {
                    sb.Append("# ").Append(scene.name).Append(scene.path.Length > 0 ? $" ({scene.path})" : "").Append('\n');
                    foreach (var go in scene.GetRootGameObjects()) Walk(go.transform, 0);
                }
            }
            if (lines > MaxHierarchyLines) sb.Append($"... cut at {MaxHierarchyLines} objects; pass root or a smaller depth.\n");
            return sb.ToString();
        }

        static object Inspect(Dictionary<string, object> a)
        {
            var obj = Resolve(Required(a, "target"));
            if (obj is GameObject go && Str(a, "component", null) == null)
            {
                var d = Reference(go);
                d["active"] = go.activeSelf;
                d["activeInHierarchy"] = go.activeInHierarchy;
                d["tag"] = go.tag;
                d["layer"] = LayerMask.LayerToName(go.layer);
                d["components"] = go.GetComponents<Component>().Select(c => c != null ? (object)c.GetType().Name : "(missing script)").ToList();
                d["children"] = go.transform.Cast<Transform>().Select(t => (object)t.name).ToList();
                return d;
            }
            var picked = Pick(obj, a);
            var result = Reference(picked);
            result["properties"] = Properties(picked, Int(a, "depth", 3));
            return result;
        }

        static object SetProperty(Dictionary<string, object> a)
        {
            var obj = Pick(Resolve(Required(a, "target")), a);
            string path = Str(a, "property", null) ?? throw new Exception("property is required.");
            if (!a.ContainsKey("value")) throw new Exception("value is required.");
            var so = new SerializedObject(obj);
            var prop = so.FindProperty(path);
            if (prop == null)
            {
                var names = new List<string>();
                var it = so.GetIterator();
                if (it.NextVisible(true)) do names.Add(it.propertyPath); while (it.NextVisible(false));
                throw new Exception($"{obj.GetType().Name} has no property '{path}'. Top-level properties: {string.Join(", ", names)}");
            }
            SetValue(prop, a["value"]);
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(obj);
            so.Update();
            return new Dictionary<string, object> { ["object"] = Reference(obj), ["property"] = path, ["value"] = Describe(so.FindProperty(path), 2) };
        }

        static object EditObject(Dictionary<string, object> a)
        {
            string action = Str(a, "action", "");
            if (action == "create")
            {
                var created = new GameObject(Str(a, "name", "GameObject"));
                Undo.RegisterCreatedObjectUndo(created, "MCP create");
                if (a.ContainsKey("parent")) created.transform.SetParent(GameObjectOf(Resolve(a["parent"])).transform, false);
                return Reference(created);
            }
            var go = GameObjectOf(Resolve(Required(a, "target")));
            switch (action)
            {
                case "delete":
                    Undo.DestroyObjectImmediate(go);
                    return "Deleted.";
                case "set_active":
                    Undo.RecordObject(go, "MCP set active");
                    go.SetActive(Bool(a, "active", true));
                    break;
                case "rename":
                    Undo.RecordObject(go, "MCP rename");
                    go.name = Str(a, "name", go.name);
                    break;
                case "reparent":
                    Undo.SetTransformParent(go.transform, a.ContainsKey("parent") && a["parent"] != null ? GameObjectOf(Resolve(a["parent"])).transform : null, "MCP reparent");
                    break;
                case "add_component":
                    var type = FindType(Str(a, "component", ""), typeof(Component));
                    Undo.AddComponent(go, type);
                    break;
                case "remove_component":
                    var component = Pick(go, a);
                    if (component is GameObject) throw new Exception("component is required.");
                    Undo.DestroyObjectImmediate(component);
                    break;
                default:
                    throw new Exception("action must be create, delete, set_active, rename, reparent, add_component or remove_component.");
            }
            EditorUtility.SetDirty(go);
            return Reference(go);
        }

        static object Menu(Dictionary<string, object> a)
        {
            string path = Str(a, "path", "");
            if (!EditorApplication.ExecuteMenuItem(path)) throw new Exception($"Menu item '{path}' does not exist or is disabled.");
            return "Executed.";
        }

        static object OpenScene(Dictionary<string, object> a)
        {
            if (EditorApplication.isPlaying) throw new Exception("Stop play mode before opening a scene.");
            string path = Str(a, "path", "");
            bool additive = Bool(a, "additive", false);
            string unsaved = Str(a, "unsaved", "refuse");
            bool dirty = LoadedScenes().Any(s => s.isDirty);
            if (dirty && !additive)
            {
                if (unsaved == "save") EditorSceneManager.SaveOpenScenes();
                else if (unsaved != "discard") throw new Exception("Open scenes have unsaved changes. Pass unsaved: \"save\" or \"discard\".");
            }
            var scene = EditorSceneManager.OpenScene(path, additive ? OpenSceneMode.Additive : OpenSceneMode.Single);
            return $"Opened {scene.path}.";
        }

        static object Save()
        {
            bool scenes = EditorApplication.isPlaying || EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();
            return EditorApplication.isPlaying ? "Assets saved (scenes are not saved in play mode)." : scenes ? "Scenes and assets saved." : "Assets saved; a scene could not be saved.";
        }

        static object FindAssets(Dictionary<string, object> a)
        {
            string folder = Str(a, "folder", null);
            int limit = Int(a, "limit", 100);
            var guids = folder != null ? AssetDatabase.FindAssets(Str(a, "filter", ""), new[] { folder }) : AssetDatabase.FindAssets(Str(a, "filter", ""));
            var sb = new StringBuilder();
            foreach (var guid in guids.Take(limit))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var type = AssetDatabase.GetMainAssetTypeAtPath(path);
                sb.Append(path).Append("  (").Append(type != null ? type.Name : "?").Append(")\n");
            }
            if (guids.Length > limit) sb.Append($"... {guids.Length - limit} more; raise limit or narrow the filter.\n");
            if (guids.Length == 0) sb.Append("No assets matched.\n");
            return sb.ToString();
        }

        static object Screenshot(Dictionary<string, object> a)
        {
            int maxWidth = Int(a, "maxWidth", 1280);
            string file = Path.Combine(Path.GetFullPath("Temp"), "mcp-shot-" + Guid.NewGuid().ToString("N") + ".png");
            ScreenCapture.CaptureScreenshot(file);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            long lastSize = -1;
            return (Func<bool, object>)(timedOut =>
            {
                if (File.Exists(file))
                {
                    long size = new FileInfo(file).Length;
                    if (size > 0 && size == lastSize)
                    {
                        var bytes = File.ReadAllBytes(file);
                        File.Delete(file);
                        return Image(bytes, maxWidth, "Game view");
                    }
                    lastSize = size;
                    return null;
                }
                if (!timedOut) return null;
                return Image(RenderCameras(), maxWidth, "Cameras only: the Game view did not render (is its tab open?), so screen-space overlay UI is missing");
            });
        }

        static byte[] RenderCameras()
        {
            var cameras = Camera.allCameras.OrderBy(c => c.depth).ToArray();
            if (cameras.Length == 0) throw new Exception("The Game view did not render and the scene has no enabled camera.");
            var rt = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            foreach (var cam in cameras)
            {
                var before = cam.targetTexture;
                cam.targetTexture = rt;
                cam.Render();
                cam.targetTexture = before;
            }
            var png = ReadBack(rt);
            RenderTexture.ReleaseTemporary(rt);
            return png;
        }

        static byte[] ReadBack(RenderTexture rt)
        {
            var before = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = before;
            var png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);
            return png;
        }

        static object Image(byte[] png, int maxWidth, string source)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(png);
            int w = tex.width, h = tex.height;
            if (maxWidth > 0 && w > maxWidth)
            {
                h = Mathf.RoundToInt(h * (maxWidth / (float)w));
                w = maxWidth;
                var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Graphics.Blit(tex, rt);
                png = ReadBack(rt);
                RenderTexture.ReleaseTemporary(rt);
            }
            Object.DestroyImmediate(tex);
            return new Dictionary<string, object> { ["png"] = System.Convert.ToBase64String(png), ["width"] = w, ["height"] = h, ["source"] = source };
        }

        static object Invoke(Dictionary<string, object> a)
        {
            var type = FindType(Str(a, "type", ""), null);
            string name = Str(a, "method", "");
            var args = a.TryGetValue("args", out var raw) && raw is List<object> list ? list : new List<object>();
            var method = type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == args.Count);
            if (method == null) throw new Exception($"{type.FullName} has no static method '{name}' taking {args.Count} argument(s).");
            var parameters = method.GetParameters();
            var values = new object[args.Count];
            for (int i = 0; i < values.Length; i++) values[i] = ConvertArgument(args[i], parameters[i].ParameterType);
            var result = method.Invoke(null, values);
            if (result == null) return method.ReturnType == typeof(void) ? "Done." : "null";
            if (result is Object unityObject) return Reference(unityObject);
            if (result is string || result.GetType().IsPrimitive) return result;
            if (result is IEnumerable sequence) return sequence.Cast<object>().Select(o => o is Object uo ? (object)Reference(uo) : o?.ToString()).ToList();
            return result.ToString();
        }

        // ---------------------------------------------------------------- objects and properties

        static IEnumerable<Scene> LoadedScenes()
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                var s = SceneManager.GetSceneAt(i);
                if (s.isLoaded) yield return s;
            }
            if (!EditorApplication.isPlaying) yield break;
            // The DontDestroyOnLoad scene is only reachable through an object that lives in it.
            var probe = new GameObject("McpBridge probe") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(probe);
            var persistent = probe.scene;
            Object.DestroyImmediate(probe);
            if (persistent.IsValid()) yield return persistent;
        }

        /// <summary>An instance id, an asset path (Assets/..., Packages/...), a scene path (Root/Child) or a scene object's name.</summary>
        static Object Resolve(object target)
        {
            string s = System.Convert.ToString(target, CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(s)) throw new Exception("target is empty.");
            if (int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int id))
            {
                var byId = EditorUtility.InstanceIDToObject(id);
                if (byId == null) throw new Exception($"No object has instance id {id} (ids change when scripts reload or play mode starts).");
                return byId;
            }
            if (s.StartsWith("Assets/") || s.StartsWith("Packages/"))
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(s);
                if (asset == null) throw new Exception($"No asset at '{s}'.");
                return asset;
            }
            var parts = s.Trim('/').Split('/');
            foreach (var scene in LoadedScenes())
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name != parts[0]) continue;
                    var t = parts.Length == 1 ? root.transform : root.transform.Find(string.Join("/", parts, 1, parts.Length - 1));
                    if (t != null) return t.gameObject;
                }
            }
            foreach (var go in UnityEngine.Resources.FindObjectsOfTypeAll<GameObject>())
                if (go.name == s && go.scene.IsValid() && go.hideFlags == HideFlags.None) return go;
            throw new Exception($"No object found for '{s}'. Use a scene path (Root/Child), an instance id from unity_hierarchy, or an asset path starting with Assets/.");
        }

        static GameObject GameObjectOf(Object obj)
        {
            if (obj is GameObject go) return go;
            if (obj is Component c) return c.gameObject;
            throw new Exception($"{obj.name} is a {obj.GetType().Name}, not a GameObject.");
        }

        /// <summary>The object itself, or the component of it named by args "component" (and "index" among several of that type).</summary>
        static Object Pick(Object obj, Dictionary<string, object> a)
        {
            string wanted = Str(a, "component", null);
            if (wanted == null) return obj;
            var go = GameObjectOf(obj);
            int index = Int(a, "index", 0);
            var matches = go.GetComponents<Component>().Where(c => c != null && IsType(c.GetType(), wanted)).ToList();
            if (index < 0 || index >= matches.Count)
                throw new Exception($"{go.name} has {matches.Count} component(s) of type '{wanted}'. Its components: {string.Join(", ", go.GetComponents<Component>().Where(c => c != null).Select(c => c.GetType().Name))}");
            return matches[index];
        }

        static bool IsType(Type t, string name)
        {
            for (; t != null; t = t.BaseType)
                if (t.Name == name || t.FullName == name) return true;
            return false;
        }

        static Type FindType(string name, Type mustDeriveFrom)
        {
            Type byShortName = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try { types = assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
                foreach (var t in types)
                {
                    if (mustDeriveFrom != null && !mustDeriveFrom.IsAssignableFrom(t)) continue;
                    if (t.FullName == name) return t;
                    if (t.Name == name && byShortName == null) byShortName = t;
                }
            }
            if (byShortName == null) throw new Exception($"No type named '{name}'" + (mustDeriveFrom != null ? $" deriving from {mustDeriveFrom.Name}." : "."));
            return byShortName;
        }

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (t = t.parent; t != null; t = t.parent) sb.Insert(0, t.name + "/");
            return sb.ToString();
        }

        static Dictionary<string, object> Reference(Object obj)
        {
            var d = new Dictionary<string, object> { ["name"] = obj.name, ["type"] = obj.GetType().Name, ["instanceId"] = obj.GetInstanceID() };
            string assetPath = AssetDatabase.GetAssetPath(obj);
            if (!string.IsNullOrEmpty(assetPath)) d["asset"] = assetPath;
            else if (obj is GameObject go) d["path"] = PathOf(go.transform);
            else if (obj is Component c) d["path"] = PathOf(c.transform);
            return d;
        }

        static Dictionary<string, object> Properties(Object obj, int depth)
        {
            var d = new Dictionary<string, object>();
            var it = new SerializedObject(obj).GetIterator();
            if (it.NextVisible(true))
                do d[it.propertyPath] = Describe(it, depth);
                while (it.NextVisible(false));
            return d;
        }

        static object Describe(SerializedProperty p, int depth)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.ArraySize:
                case SerializedPropertyType.Character:
                    return p.longValue;
                case SerializedPropertyType.Boolean: return p.boolValue;
                case SerializedPropertyType.Float:
                    return p.numericType == SerializedPropertyNumericType.Double ? p.doubleValue : Math.Round(p.floatValue, 6);
                case SerializedPropertyType.String: return p.stringValue;
                case SerializedPropertyType.Color: return "#" + ColorUtility.ToHtmlStringRGBA(p.colorValue);
                case SerializedPropertyType.ObjectReference:
                    return p.objectReferenceValue != null ? Reference(p.objectReferenceValue) : null;
                case SerializedPropertyType.Enum:
                    return p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length ? p.enumNames[p.enumValueIndex] : (object)p.intValue;
                case SerializedPropertyType.Vector2: return Numbers(p.vector2Value.x, p.vector2Value.y);
                case SerializedPropertyType.Vector3: return Numbers(p.vector3Value.x, p.vector3Value.y, p.vector3Value.z);
                case SerializedPropertyType.Vector4: return Numbers(p.vector4Value.x, p.vector4Value.y, p.vector4Value.z, p.vector4Value.w);
                case SerializedPropertyType.Vector2Int: return Numbers(p.vector2IntValue.x, p.vector2IntValue.y);
                case SerializedPropertyType.Vector3Int: return Numbers(p.vector3IntValue.x, p.vector3IntValue.y, p.vector3IntValue.z);
                case SerializedPropertyType.Quaternion:
                    var euler = p.quaternionValue.eulerAngles;
                    return Numbers(euler.x, euler.y, euler.z);
                case SerializedPropertyType.Rect:
                    var r = p.rectValue;
                    return Numbers(r.x, r.y, r.width, r.height);
                case SerializedPropertyType.Generic:
                case SerializedPropertyType.ManagedReference:
                    if (p.isArray)
                    {
                        var items = new List<object>();
                        for (int i = 0; i < p.arraySize && i < MaxArrayItems; i++)
                            items.Add(depth > 0 ? Describe(p.GetArrayElementAtIndex(i), depth - 1) : "...");
                        if (p.arraySize > MaxArrayItems) items.Add($"... {p.arraySize - MaxArrayItems} more (array size {p.arraySize})");
                        return items;
                    }
                    if (depth <= 0) return "{...}";
                    var fields = new Dictionary<string, object>();
                    var child = p.Copy();
                    var end = p.GetEndProperty();
                    if (child.NextVisible(true))
                    {
                        do
                        {
                            if (SerializedProperty.EqualContents(child, end)) break;
                            fields[child.name] = Describe(child, depth - 1);
                        }
                        while (child.NextVisible(false));
                    }
                    return fields;
                default:
                    return $"({p.propertyType})";
            }
        }

        static List<object> Numbers(params float[] values) => values.Select(v => (object)Math.Round(v, 5)).ToList();

        static void SetValue(SerializedProperty p, object v)
        {
            switch (p.propertyType)
            {
                case SerializedPropertyType.Integer:
                case SerializedPropertyType.LayerMask:
                case SerializedPropertyType.Character:
                    p.longValue = System.Convert.ToInt64(v, CultureInfo.InvariantCulture);
                    break;
                case SerializedPropertyType.ArraySize:
                    p.intValue = System.Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    break;
                case SerializedPropertyType.Boolean:
                    p.boolValue = v is bool b ? b : bool.Parse(v.ToString());
                    break;
                case SerializedPropertyType.Float:
                    p.doubleValue = System.Convert.ToDouble(v, CultureInfo.InvariantCulture);
                    break;
                case SerializedPropertyType.String:
                    p.stringValue = v != null ? v.ToString() : "";
                    break;
                case SerializedPropertyType.Enum:
                    if (v is string enumName)
                    {
                        int at = Array.FindIndex(p.enumNames, n => string.Equals(n, enumName, StringComparison.OrdinalIgnoreCase));
                        if (at < 0) throw new Exception($"'{enumName}' is not one of: {string.Join(", ", p.enumNames)}");
                        p.enumValueIndex = at;
                    }
                    else p.enumValueIndex = System.Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    break;
                case SerializedPropertyType.Color:
                    if (v is string html)
                    {
                        if (!ColorUtility.TryParseHtmlString(html, out var parsed)) throw new Exception($"'{html}' is not a colour (use #RRGGBB, #RRGGBBAA or [r,g,b,a]).");
                        p.colorValue = parsed;
                    }
                    else
                    {
                        var c = Floats(v, 3, 4);
                        p.colorValue = new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f);
                    }
                    break;
                case SerializedPropertyType.Vector2: { var f = Floats(v, 2, 2); p.vector2Value = new Vector2(f[0], f[1]); break; }
                case SerializedPropertyType.Vector3: { var f = Floats(v, 3, 3); p.vector3Value = new Vector3(f[0], f[1], f[2]); break; }
                case SerializedPropertyType.Vector4: { var f = Floats(v, 4, 4); p.vector4Value = new Vector4(f[0], f[1], f[2], f[3]); break; }
                case SerializedPropertyType.Vector2Int: { var f = Floats(v, 2, 2); p.vector2IntValue = new Vector2Int((int)f[0], (int)f[1]); break; }
                case SerializedPropertyType.Vector3Int: { var f = Floats(v, 3, 3); p.vector3IntValue = new Vector3Int((int)f[0], (int)f[1], (int)f[2]); break; }
                case SerializedPropertyType.Quaternion: { var f = Floats(v, 3, 3); p.quaternionValue = Quaternion.Euler(f[0], f[1], f[2]); break; }
                case SerializedPropertyType.Rect: { var f = Floats(v, 4, 4); p.rectValue = new Rect(f[0], f[1], f[2], f[3]); break; }
                case SerializedPropertyType.ObjectReference:
                    p.objectReferenceValue = v == null || v as string == "" ? null : ReferenceFor(p, v);
                    break;
                case SerializedPropertyType.Generic when p.isArray:
                    p.arraySize = System.Convert.ToInt32(v, CultureInfo.InvariantCulture);
                    break;
                default:
                    throw new Exception($"Properties of type {p.propertyType} cannot be set directly; set one of the fields inside (e.g. {p.propertyPath}.x).");
            }
        }

        /// <summary>The object a reference property should point at: the target itself, one of its components, or a sub-asset (a Sprite inside a texture).</summary>
        static Object ReferenceFor(SerializedProperty p, object v)
        {
            var main = Resolve(v);
            string wanted = p.type.StartsWith("PPtr<") ? p.type.Substring(5).TrimEnd('>').TrimStart('$') : null;
            var candidates = new List<Object> { main };
            if (main is GameObject go) candidates.AddRange(go.GetComponents<Component>().Where(c => c != null));
            string assetPath = AssetDatabase.GetAssetPath(main);
            if (!string.IsNullOrEmpty(assetPath) && !(main is SceneAsset)) candidates.AddRange(AssetDatabase.LoadAllAssetsAtPath(assetPath).Where(o => o != null));
            if (wanted != null)
            {
                var match = candidates.FirstOrDefault(c => IsType(c.GetType(), wanted));
                if (match != null) return match;
            }
            return main;
        }

        static float[] Floats(object v, int min, int max)
        {
            float[] values;
            if (v is List<object> list) values = list.Select(o => System.Convert.ToSingle(o, CultureInfo.InvariantCulture)).ToArray();
            else if (v is string s) values = s.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            else values = new[] { System.Convert.ToSingle(v, CultureInfo.InvariantCulture) };
            if (values.Length < min || values.Length > max)
                throw new Exception(min == max ? $"Expected {min} numbers, got {values.Length}." : $"Expected {min} to {max} numbers, got {values.Length}.");
            return values;
        }

        static object ConvertArgument(object v, Type type)
        {
            if (v == null) return null;
            if (type == typeof(string)) return System.Convert.ToString(v, CultureInfo.InvariantCulture);
            if (type.IsEnum) return v is string s ? Enum.Parse(type, s, true) : Enum.ToObject(type, v);
            if (typeof(Object).IsAssignableFrom(type))
            {
                var obj = Resolve(v);
                if (type.IsInstanceOfType(obj)) return obj;
                if (obj is GameObject go && typeof(Component).IsAssignableFrom(type)) return go.GetComponent(type);
                throw new Exception($"{obj.name} is not a {type.Name}.");
            }
            if (type.IsInstanceOfType(v)) return v;
            return System.Convert.ChangeType(v, type, CultureInfo.InvariantCulture);
        }

        // ---------------------------------------------------------------- arguments

        static object Required(Dictionary<string, object> a, string key) =>
            a.TryGetValue(key, out var v) && v != null ? v : throw new Exception($"{key} is required.");

        static string Str(Dictionary<string, object> a, string key, string fallback) =>
            a.TryGetValue(key, out var v) && v != null ? System.Convert.ToString(v, CultureInfo.InvariantCulture) : fallback;

        static int Int(Dictionary<string, object> a, string key, int fallback) =>
            a.TryGetValue(key, out var v) && v != null ? System.Convert.ToInt32(v, CultureInfo.InvariantCulture) : fallback;

        static bool Bool(Dictionary<string, object> a, string key, bool fallback) =>
            a.TryGetValue(key, out var v) && v != null ? (v is bool b ? b : bool.Parse(v.ToString())) : fallback;

        // ---------------------------------------------------------------- console capture

        static void OnLog(string message, string stack, LogType type)
        {
            lock (logs)
            {
                logs.Add(new LogLine { time = DateTime.Now.ToString("HH:mm:ss"), type = type.ToString().ToLowerInvariant(), message = message, stack = stack });
                if (logs.Count > MaxLogs) logs.RemoveRange(0, logs.Count - MaxLogs);
            }
        }

        static void OnAssemblyCompiled(string assembly, CompilerMessage[] messages)
        {
            lock (compileErrors)
                foreach (var m in messages)
                    if (m.type == CompilerMessageType.Error) compileErrors.Add(m.message);
        }

        /// <summary>Captured lines survive script reloads (and entering play mode) in SessionState.</summary>
        static void SaveLogs()
        {
            lock (logs)
            {
                var list = logs.Select(l => (object)new List<object> { l.time, l.type, l.message, l.stack }).ToList();
                SessionState.SetString(LogKey, Json.Write(list));
            }
        }

        static void RestoreLogs()
        {
            string saved = SessionState.GetString(LogKey, "");
            if (saved.Length == 0) return;
            try
            {
                foreach (var item in (List<object>)Json.Parse(saved))
                {
                    var f = (List<object>)item;
                    logs.Add(new LogLine { time = (string)f[0], type = (string)f[1], message = (string)f[2], stack = (string)f[3] });
                }
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------------- JSON

        /// <summary>Minimal JSON: objects are Dictionary&lt;string, object&gt;, arrays List&lt;object&gt;, numbers long or double.</summary>
        static class Json
        {
            public static object Parse(string s)
            {
                int i = 0;
                var value = Value(s, ref i);
                Skip(s, ref i);
                if (i != s.Length) throw new FormatException("Unexpected text after the JSON value.");
                return value;
            }

            static void Skip(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }

            static object Value(string s, ref int i)
            {
                Skip(s, ref i);
                if (i >= s.Length) throw new FormatException("Unexpected end of JSON.");
                char c = s[i];
                if (c == '{')
                {
                    i++;
                    var d = new Dictionary<string, object>();
                    Skip(s, ref i);
                    if (s[i] == '}') { i++; return d; }
                    while (true)
                    {
                        Skip(s, ref i);
                        string key = Text(s, ref i);
                        Skip(s, ref i);
                        if (s[i++] != ':') throw new FormatException("Expected ':' in JSON object.");
                        d[key] = Value(s, ref i);
                        Skip(s, ref i);
                        char next = s[i++];
                        if (next == '}') return d;
                        if (next != ',') throw new FormatException("Expected ',' or '}' in JSON object.");
                    }
                }
                if (c == '[')
                {
                    i++;
                    var list = new List<object>();
                    Skip(s, ref i);
                    if (s[i] == ']') { i++; return list; }
                    while (true)
                    {
                        list.Add(Value(s, ref i));
                        Skip(s, ref i);
                        char next = s[i++];
                        if (next == ']') return list;
                        if (next != ',') throw new FormatException("Expected ',' or ']' in JSON array.");
                    }
                }
                if (c == '"') return Text(s, ref i);
                if (string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
                if (string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
                if (string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
                string number = s.Substring(start, i - start);
                if (number.Length == 0) throw new FormatException($"Unexpected character '{c}' in JSON.");
                if (long.TryParse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole)) return whole;
                return double.Parse(number, CultureInfo.InvariantCulture);
            }

            static string Text(string s, ref int i)
            {
                if (s[i] != '"') throw new FormatException("Expected a JSON string.");
                i++;
                var sb = new StringBuilder();
                while (true)
                {
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    c = s[i++];
                    switch (c)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 't': sb.Append('\t'); break;
                        case 'r': sb.Append('\r'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'u':
                            sb.Append((char)System.Convert.ToInt32(s.Substring(i, 4), 16));
                            i += 4;
                            break;
                        default: sb.Append(c); break;
                    }
                }
            }

            public static string Write(object value)
            {
                var sb = new StringBuilder();
                Write(value, sb);
                return sb.ToString();
            }

            static void Write(object value, StringBuilder sb)
            {
                switch (value)
                {
                    case null: sb.Append("null"); break;
                    case string s: Quote(s, sb); break;
                    case bool b: sb.Append(b ? "true" : "false"); break;
                    case float f:
                        sb.Append(float.IsNaN(f) || float.IsInfinity(f) ? "null" : f.ToString("R", CultureInfo.InvariantCulture));
                        break;
                    case double d:
                        sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : d.ToString("R", CultureInfo.InvariantCulture));
                        break;
                    case IDictionary<string, object> dict:
                        sb.Append('{');
                        bool first = true;
                        foreach (var pair in dict)
                        {
                            if (!first) sb.Append(',');
                            first = false;
                            Quote(pair.Key, sb);
                            sb.Append(':');
                            Write(pair.Value, sb);
                        }
                        sb.Append('}');
                        break;
                    case IEnumerable sequence:
                        sb.Append('[');
                        bool firstItem = true;
                        foreach (var item in sequence)
                        {
                            if (!firstItem) sb.Append(',');
                            firstItem = false;
                            Write(item, sb);
                        }
                        sb.Append(']');
                        break;
                    default:
                        if (value.GetType().IsPrimitive) sb.Append(System.Convert.ToString(value, CultureInfo.InvariantCulture));
                        else Quote(value.ToString(), sb);
                        break;
                }
            }

            static void Quote(string s, StringBuilder sb)
            {
                sb.Append('"');
                foreach (char c in s)
                {
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                            else sb.Append(c);
                            break;
                    }
                }
                sb.Append('"');
            }
        }
    }
}
