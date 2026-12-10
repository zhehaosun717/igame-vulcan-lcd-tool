using System;
using System.Collections.Generic;
using System.Linq;

namespace GpuLcd {
    // Pure state machine: no device I/O, UI or user prompt storage.
    public sealed class LinkEvent {
        public string hook_event_name = "", session_id = "", turn_id = "";
        public string client = "codex";
        public string transcript_path = "";
        public string state = ""; // DSH start-only initial state; legacy events may omit it.
    }
    // Wire mapping and acknowledgements are pure: tests never need a live SignalRGB process.
    public static class SignalProtocol {
        public static string TaskEvent(string state, string client) {
            if (state == "idle") return "idle";
            if (!LinkState.KnownClient(client) || (state != "working" && state != "waiting" && state != "done")) return null;
            return client == "codex" ? state : client + "@" + state;
        }
        public static string Event(string state, string client, bool night, bool wake, long idleEpoch, int offset, decimal rate) {
            if (night) return "sleep";
            if (wake) return "wake";
            if (state == "idle" && idleEpoch > 0) {
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                return "idle@" + idleEpoch.ToString(culture) + "@" + offset.ToString(culture) + "@" +
                    Math.Max(95m, Math.Min(105m, rate)).ToString("0.00", culture);
            }
            return TaskEvent(state, client) ?? "idle";
        }
        public static bool LatestAck(string logs, out string marker, out string state, out string client) {
            marker = state = client = "";
            var matches = System.Text.RegularExpressions.Regex.Matches(logs ?? "",
                @"GpuLcdState=(idle|working|waiting|done);seq=[0-9]+(?:;client=(?>([^\s;,""\\}\]]*)))?(?![A-Za-z0-9_-]|;client=)");
            foreach (System.Text.RegularExpressions.Match match in matches) {
                string source = match.Groups[2].Success ? match.Groups[2].Value : "codex";
                if (!LinkState.KnownClient(source)) continue;
                marker = match.Value; state = match.Groups[1].Value; client = source;
            }
            return marker != "";
        }
        // Persistent "nightMode" effect property, as read_effectsettings prints it (one property per content item,
        // e.g. "property: nightMode,type: boolean,value: true,"). null: the loaded template has no such property.
        public static bool? NightProperty(string settings) {
            foreach (var item in (settings ?? "").Split('\n')) {
                if (!System.Text.RegularExpressions.Regex.IsMatch(item, @"(?:^|,)property: nightMode,")) continue;
                var m = System.Text.RegularExpressions.Regex.Match(item, @"(?:^|,)value: ([^,]*),");
                if (!m.Success) return null;
                string v = m.Groups[1].Value.Trim().ToLowerInvariant();
                if (v == "true" || v == "1") return true;
                if (v == "false" || v == "0") return false;
                return null;
            }
            return null;
        }
        // Newest "GpuLcdBoot=<ms>" marker the template prints on its first frame after (re)loading; 0 when none.
        // Canvas logs are listed newest first, so the maximum is taken instead of the last match.
        public static long LatestBoot(string logs) {
            long best = 0;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(logs ?? "", @"GpuLcdBoot=([0-9]{1,15})(?![0-9])")) {
                long v; if (long.TryParse(m.Groups[1].Value, out v) && v > best) best = v;
            }
            return best;
        }
    }
    public sealed class LinkState {
        sealed class Entry {
            public string Turn, State, Client;
            public DateTime Updated;
            public DateTime Started; // When this turn began (UserPromptSubmit, or the first event seen for it).
            public bool Closed;
        }
        readonly Dictionary<string, Entry> sessions = new Dictionary<string, Entry>();
        public void Clear() { sessions.Clear(); clientSince = DateTime.MinValue; CurrentSession = ""; }
        public void ClearClient(string client) {
            foreach(var k in sessions.Where(kv=>kv.Value.Client==client).Select(kv=>kv.Key).ToArray()) sessions.Remove(k);
        }
        public string CurrentClient = "codex";
        // Session key ("client:session_id") behind the shown state; empty when idle. Diagnostics only.
        public string CurrentSession = "";
        // Two clients both waiting: the one shown stays at least this long, so alternating prompts do not flip
        // the LCD animation and the lights every few seconds. Working uses a stronger rule (see Current).
        public const int ClientHoldSeconds = 15;
        // A turn that just finished is shown this long even while other sessions keep working.
        public const int DoneShowSeconds = 10;
        DateTime clientSince = DateTime.MinValue;
        public object[] Snapshot() {
            return sessions.Select(kv => (object)new {session=kv.Key,turn=kv.Value.Turn,state=kv.Value.State,closed=kv.Value.Closed}).ToArray();
        }
        public bool ApplyCompletion(LinkEvent e,DateTime now) {
            Entry p;
            if(e.client!="codex" || !sessions.TryGetValue("codex:"+e.session_id,out p) ||
                p.Closed || p.Turn!=e.turn_id || string.IsNullOrEmpty(e.turn_id))return false;
            Apply(e,now);return true;
        }
        // Claude Code's Notification hook is not only for permission prompts: "idle_prompt" fires about a minute
        // after a finished turn. It must not turn that session back into "waiting"; it means the turn is over, which
        // also closes a session whose Stop event was lost. Other types (e.g. auth_success) are ignored.
        // Older versions send no type: every notification was a prompt.
        public static string ClaudeEventName(string hookEventName, string notificationType) {
            if (hookEventName != "Notification") return hookEventName;
            if (string.IsNullOrEmpty(notificationType) || notificationType == "permission_prompt" || notificationType == "elicitation_dialog")
                return "PermissionRequest";
            return notificationType == "idle_prompt" ? "Stop" : hookEventName;
        }
        public static bool KnownClient(string client) { return client == "codex" || client == "claude" || client == "dsh" || client == "antigravity"; }
        public static string ResolveDemoClient(string client) {
            return string.IsNullOrEmpty(client) ? "codex" : KnownClient(client) ? client : null;
        }
        public static bool ClientEnabled(string client, bool codex, bool claude, bool dsh, bool antigravity = false) {
            return client == "codex" ? codex : client == "claude" ? claude : client == "dsh" ? dsh : client == "antigravity" && antigravity;
        }
        public static string AntigravityEventName(string hookEventName, int invocationNum, string toolName, bool requestFeedback, string terminationReason) {
            if (hookEventName == "PreInvocation") return invocationNum <= 0 ? "UserPromptSubmit" : "PostToolUse";
            if (hookEventName == "PreToolUse") {
                string tool = (toolName ?? "").Trim();
                if (string.Equals(tool, "ask_question", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tool, "notify_user", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(tool, "request_user_input", StringComparison.OrdinalIgnoreCase))
                    return "PermissionRequest";
                if ((string.Equals(tool, "write_file", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(tool, "edit_file", StringComparison.OrdinalIgnoreCase)) && requestFeedback)
                    return "PermissionRequest";
                return "";
            }
            if (hookEventName == "PostToolUse") return "PostToolUse";
            if (hookEventName == "Stop")
                return string.Equals(terminationReason, "USER_CANCELED", StringComparison.OrdinalIgnoreCase) ? "Interrupt" : "Stop";
            return "";
        }
        public void Apply(LinkEvent e, DateTime now) {
            if (e == null || !KnownClient(e.client) || string.IsNullOrEmpty(e.session_id) || e.session_id.Length > 200) return;
            string client = e.client;
            string key = client + ":" + e.session_id;
            Entry p;
            sessions.TryGetValue(key, out p);
            string evt = e.hook_event_name;
            if (evt == "SessionEnd" || evt == "Interrupt") {
                if (p != null && (string.IsNullOrEmpty(e.turn_id) || e.turn_id == p.Turn))
                    sessions.Remove(key);
                return;
            }
            bool start = evt == "UserPromptSubmit";
            bool dshStart = client == "dsh" && start;
            if (dshStart && !string.IsNullOrEmpty(e.state) && e.state != "working" && e.state != "waiting") return;
            bool waitingStart = dshStart && e.state == "waiting";
            if (evt != "PreToolUse" && evt != "PostToolUse" &&
                evt != "PermissionRequest" && evt != "Stop" && !start) return;
            if (p != null && e.turn_id != p.Turn && !start) return;
            if (p != null && p.Closed && e.turn_id == p.Turn && !start) return;
            if (p == null || start) p = new Entry { Turn = e.turn_id, Started = now };
            p.Client = client;
            p.State = evt == "PermissionRequest" || waitingStart ? "waiting" : evt == "Stop" ? "done" : "working";
            p.Closed = evt == "Stop";
            p.Updated = now;
            sessions[key] = p;
        }
        // One answer for the GPU LCD, SignalRGB and the dot-matrix screen. Priority:
        //   waiting (preempts at once)  >  a turn finished within DoneShowSeconds  >  working  >  older done.
        // Working follows the session whose current turn started first and stays on it until that turn ends
        // (Stop / SessionEnd / Interrupt / 30-minute expiry), so parallel sessions do not alternate.
        // A new turn of the same session (UserPromptSubmit) replaces its entry, ending its done display at once.
        public string Current(DateTime now) {
            foreach (var k in sessions.Where(kv => (now - kv.Value.Updated).TotalMinutes > 30).Select(kv => kv.Key).ToArray())
                sessions.Remove(k);
            var waiting = sessions.Where(kv => kv.Value.State == "waiting")
                .OrderByDescending(kv => kv.Value.Updated).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            if (waiting.Count > 0) {
                var pick = waiting[0];
                bool held = pick.Value.Client != CurrentClient && (now - clientSince).TotalSeconds < ClientHoldSeconds &&
                    waiting.Any(x => x.Value.Client == CurrentClient);
                if (held) pick = waiting.First(x => x.Value.Client == CurrentClient);
                Show(pick.Key, pick.Value.Client, now);
                return "waiting";
            }
            var fresh = sessions.Where(kv => kv.Value.State == "done" && (now - kv.Value.Updated).TotalSeconds < DoneShowSeconds)
                .OrderByDescending(kv => kv.Value.Updated).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            if (fresh.Count > 0) { Show(fresh[0].Key, fresh[0].Value.Client, now); return "done"; }
            var working = sessions.Where(kv => kv.Value.State == "working")
                .OrderBy(kv => kv.Value.Started).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            if (working.Count > 0) { Show(working[0].Key, working[0].Value.Client, now); return "working"; }
            var done = sessions.Where(kv => kv.Value.State == "done" &&
                    (now - kv.Value.Updated).TotalSeconds < (kv.Value.Client == "claude" ? 120 : 30))
                .OrderByDescending(kv => kv.Value.Updated).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            if (done.Count > 0) { Show(done[0].Key, done[0].Value.Client, now); return "done"; }
            clientSince = DateTime.MinValue; CurrentSession = "";
            return "idle";
        }
        void Show(string key, string client, DateTime now) {
            if (client != CurrentClient || clientSince == DateTime.MinValue) { CurrentClient = client; clientSince = now; }
            CurrentSession = key;
        }
    }
    // GPU LCD playback decisions for the link, kept pure so the restore/re-send rules are testable offline.
    public static class ScreenLink {
        public static string Movie(string state, string client) {
            if (state != "working" && state != "waiting" && state != "done") return null;
            string prefix = client == "claude" ? "cc" : client == "dsh" ? "ds" : client == "antigravity" ? "ag" : "cx";
            return prefix + (state == "working" ? "work.savi" : state == "waiting" ? "ask.savi" : "done.savi");
        }
        // Whether TickLinks must (re)send the link animation. Besides a state or client change, a non-idle link whose
        // screen was put back on the default animation (by a timed external restore) is re-sent on the next tick.
        public static bool NeedsApply(string state, string client, string applied, string appliedClient,
            string playing, string defaultMovie) {
            if (state != applied) return true;
            if (state == "idle") return false;
            if (client != appliedClient) return true;
            return !string.IsNullOrEmpty(defaultMovie) && playing == defaultMovie && Movie(state, client) != defaultMovie;
        }
        // The revert timer (armed only by external "flash X seconds") fired: restore the default animation only when
        // the link is idle; otherwise hand the screen back to the current link animation.
        public static bool RevertToDefault(string linkState) { return linkState == "idle"; }
    }
}
