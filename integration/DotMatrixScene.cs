using System;
using System.Collections.Generic;

namespace GpuLcd {
    // Pure mapping from the merged assistant state to a Dot Matrix Studio scene: no I/O.
    // All colours come from BrandPalette (generated from integration/palette.json); DMS never has to
    // guess a colour, and night mode is an explicit "off" scene rather than an empty pixel-art frame.
    public static class DotMatrixScene {
        // Identifies what the feed wants on the panel, so a scene is only sent when it changes.
        public static string Key(string state, string client, bool night) {
            if (night) return "off";
            if (!IsActive(state)) return "idle";
            return state + "/" + ClientKey(client);
        }

        // The JSON body for POST /api/scene. Optional fields are left out (the panel rejects nulls).
        public static Dictionary<string, object> For(string state, string client, bool night) {
            if (night) return new Dictionary<string, object> { { "kind", "off" } };
            if (!IsActive(state)) return new Dictionary<string, object> {
                { "kind", "status" }, { "status", "idle" }, { "color", BrandPalette.IdleColor }
            };
            string color = BrandPalette.ColorFor(ClientKey(client), state) ?? BrandPalette.ColorFor("codex", state);
            return new Dictionary<string, object> { { "kind", "status" }, { "status", state }, { "color", color } };
        }

        // Night frame understood by older Dot Matrix Studio versions that do not know kind:"off".
        public static Dictionary<string, object> LegacyNight() {
            return new Dictionary<string, object> {
                { "kind", "pixels" }, { "frames", new[] { new string[0] } }, { "palette", new Dictionary<string, string>() }
            };
        }

        // Whether a reported feed scene is the one we sent (only used in DotMatrixLegacyMode).
        public static bool Matches(Dictionary<string, object> sent, Dictionary<string, object> shown) {
            if (shown == null) return false;
            foreach (var field in new[] { "kind", "status", "label" }) {
                object a, b;
                bool hasA = sent.TryGetValue(field, out a), hasB = shown.TryGetValue(field, out b);
                if (hasA != hasB || (hasA && Convert.ToString(a) != Convert.ToString(b))) return false;
            }
            object sentColor, shownColor;
            if (sent.TryGetValue("color", out sentColor) && shown.TryGetValue("color", out shownColor) &&
                !string.Equals(Convert.ToString(sentColor).TrimStart('#'), Convert.ToString(shownColor).TrimStart('#'), StringComparison.OrdinalIgnoreCase))
                return false;
            if (Convert.ToString(sent["kind"]) != "pixels") return true;
            // The only legacy pixels scene we send is the blank panel; someone else's pixel art is not it.
            object frames;
            var list = shown.TryGetValue("frames", out frames) ? frames as object[] : null;
            return list != null && list.Length == 1 && list[0] is object[] && ((object[])list[0]).Length == 0;
        }

        static string ClientKey(string client) { return client == "claude" ? "claude" : client == "dsh" ? "dsh" : client == "antigravity" ? "antigravity" : "codex"; }
        static bool IsActive(string state) { return state == "working" || state == "waiting" || state == "done"; }
    }
}
