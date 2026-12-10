using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Web.Script.Serialization;
namespace GpuLcd {
    static class Hook {
        static object DictGet(Dictionary<string, object> d, params string[] keys) {
            if (d == null) return null;
            foreach (var k in keys) {
                object v;
                if (d.TryGetValue(k, out v) && v != null) return v;
            }
            return null;
        }
        static bool ToBool(object v) {
            if (v is bool) return (bool)v;
            bool b;
            return v != null && bool.TryParse(Convert.ToString(v), out b) && b;
        }
        static int ToInt(object v, int fallback = 0) {
            if (v == null) return fallback;
            try { return Convert.ToInt32(v); } catch { return fallback; }
        }
        // Notification only. Never authorize, reject, or add model context.
        static int Main(string[] args) {
            bool stop = false;
            string client = args.Length > 0 && (args[0] == "claude" || args[0] == "dsh" || args[0] == "antigravity") ? args[0] : "codex";
            string agyEvent = args.Length > 1 ? args[1] : "";
            try {
                string raw = Console.In.ReadToEnd();
                int maxBytes = client == "antigravity" ? 4 * 1024 * 1024 : 1024 * 1024;
                if (raw.Length > maxBytes) return 0;
                var j = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
                var input = j.DeserializeObject(raw) as Dictionary<string, object>;
                if (input == null) return 0;
                Func<string, string> get = k => input.ContainsKey(k) && input[k] != null ? Convert.ToString(input[k]) : "";
                LinkEvent e;
                if (client == "antigravity") {
                    string hookName = get("hookEventName");
                    if (!string.IsNullOrEmpty(hookName)) agyEvent = hookName;
                    var toolCall = DictGet(input, "toolCall") as Dictionary<string, object>;
                    string toolName = Convert.ToString(DictGet(toolCall, "name") ?? "");
                    var toolArgs = DictGet(toolCall, "args") as Dictionary<string, object>;
                    var artMeta = DictGet(toolArgs, "ArtifactMetadata", "artifactMetadata") as Dictionary<string, object>;
                    bool reqFeedback = ToBool(DictGet(artMeta, "RequestFeedback", "requestFeedback"));
                    int invocationNum = ToInt(DictGet(input, "invocationNum"), 0);
                    string termReason = get("terminationReason");
                    e = new LinkEvent {
                        client = "antigravity",
                        hook_event_name = LinkState.AntigravityEventName(agyEvent, invocationNum, toolName, reqFeedback, termReason),
                        session_id = get("conversationId"),
                        turn_id = "",
                        transcript_path = get("transcriptPath")
                    };
                    if (string.IsNullOrEmpty(e.hook_event_name) || string.IsNullOrEmpty(e.session_id)) return 0;
                } else {
                    stop = get("hook_event_name") == "Stop";
                    e = new LinkEvent {
                        hook_event_name = get("hook_event_name"),
                        session_id = get("session_id"),
                        turn_id = get("turn_id"),
                        transcript_path = get("transcript_path"),
                        client = client
                    };
                    if (e.client == "claude") e.hook_event_name = LinkState.ClaudeEventName(e.hook_event_name, get("notification_type"));
                }
                if (e.session_id.Length > 200 || e.turn_id.Length > 200) return 0;
                try {
                    var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GpuLcdTool");
                    Directory.CreateDirectory(dir);
                    var log = Path.Combine(dir, "hook-events.jsonl");
                    if (File.Exists(log) && new FileInfo(log).Length > 1024 * 1024) File.WriteAllText(log, "");
                    File.AppendAllText(log, j.Serialize(new { utc = DateTime.UtcNow.ToString("o"), evt = e.hook_event_name, session = e.session_id, turn = e.turn_id, transcript = e.transcript_path }) + Environment.NewLine);
                } catch { }
                using (var p = new NamedPipeClientStream(".", "GpuLcdEvents", PipeDirection.InOut)) {
                    p.Connect(400);
                    var w = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                    var r = new StreamReader(p, Encoding.UTF8);
                    w.WriteLine(j.Serialize(e));
                    var read = r.ReadLineAsync();
                    read.Wait(400);
                }
            } catch { } // A missing screen must never block the assistant.
            finally {
                if (client == "antigravity") {
                    if (agyEvent == "Stop") Console.WriteLine("{\"decision\":\"\"}");
                    else if (agyEvent != "PreToolUse") Console.WriteLine("{}");
                } else if (stop) {
                    Console.WriteLine("{}");
                }
            }
            return 0;
        }
    }
}
