using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace GpuLcd {
    // Scene mapping, palette sync, agent-api.json parsing, HTTP fallback and DotFeedRunner scheduling.
    // Only loopback fake servers on random ports and simulated clocks; never touches a real panel or app.
    static class DotMatrixTests {
        static int count;
        static void Equal(object expected, object actual, string what) {
            if (!Equals(expected, actual)) throw new Exception(what + ": expected " + expected + ", got " + actual);
            count++;
        }
        static void True(bool condition, string what) { if (!condition) throw new Exception(what); count++; }
        static string Json(object value) { return new JavaScriptSerializer().Serialize(value); }

        // Reads one HTTP request from a NetworkStream (test bodies are ASCII JSON).
        static string ReadRequest(NetworkStream stream, out string token) {
            var reader = new StreamReader(stream, Encoding.ASCII, false);
            string requestLine = reader.ReadLine();
            token = ""; int length = 0; string line;
            while (!string.IsNullOrEmpty(line = reader.ReadLine())) {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                string name = line.Substring(0, colon).Trim(), val = line.Substring(colon + 1).Trim();
                if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) length = int.Parse(val);
                if (name.Equals("x-matrix-token", StringComparison.OrdinalIgnoreCase)) token = val;
            }
            var chars = new char[length];
            int read = 0; while (read < length) { int n = reader.Read(chars, read, length - read); if (n <= 0) break; read += n; }
            return requestLine + "\n" + new string(chars, 0, read);
        }

        static void WriteResponse(NetworkStream stream, int status, string response) {
            var bytes = Encoding.UTF8.GetBytes(response);
            var head = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + " X\r\nContent-Type: application/json\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
            stream.Write(head, 0, head.Length); stream.Write(bytes, 0, bytes.Length);
        }

        // One request, one canned response; records what arrived.
        sealed class FakePanel {
            public string RequestLine = "", Body = "", Token = "";
            public int Port;
            readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            readonly Thread thread;
            public FakePanel(int status, string response) {
                listener.Start(); Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(() => {
                    using (var client = listener.AcceptTcpClient()) {
                        var parts = ReadRequest(client.GetStream(), out Token).Split(new[] { "\n" }, 2, StringSplitOptions.None);
                        RequestLine = parts[0]; Body = parts.Length > 1 ? parts[1] : "";
                        WriteResponse(client.GetStream(), status, response);
                    }
                    listener.Stop();
                }) { IsBackground = true };
                thread.Start();
            }
            public void Wait() { thread.Join(3000); }
        }

        // Handles many sequential requests on one loopback port with a queue of (status, body) responses.
        sealed class MultiFakeServer : IDisposable {
            public int Port;
            public readonly List<string> Paths = new List<string>(), Bodies = new List<string>(), Tokens = new List<string>();
            readonly Queue<KeyValuePair<int, string>> responses = new Queue<KeyValuePair<int, string>>();
            readonly object gate = new object();
            readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            readonly Thread thread;
            volatile bool running = true;

            public MultiFakeServer() {
                listener.Start(); Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(Loop) { IsBackground = true }; thread.Start();
            }
            public void Enqueue(int status, string json) { lock (gate) responses.Enqueue(new KeyValuePair<int, string>(status, json)); }
            void Loop() {
                while (running) {
                    TcpClient client;
                    try { client = listener.AcceptTcpClient(); } catch { break; }
                    try {
                        using (client) {
                            var stream = client.GetStream();
                            string token, req = ReadRequest(stream, out token);
                            var parts = req.Split(new[] { "\n" }, 2, StringSplitOptions.None);
                            var headParts = parts[0].Split(' ');
                            string method = headParts.Length > 0 ? headParts[0] : "", path = headParts.Length > 1 ? headParts[1] : "";
                            int status = 200; string json = "{\"success\":true,\"data\":{\"shown\":true}}";
                            lock (gate) {
                                Paths.Add(method + " " + path); Bodies.Add(parts.Length > 1 ? parts[1] : ""); Tokens.Add(token);
                                if (responses.Count > 0) { var r = responses.Dequeue(); status = r.Key; json = r.Value; }
                            }
                            WriteResponse(stream, status, json);
                        }
                    } catch { }
                }
            }
            public int Count { get { lock (gate) return Paths.Count; } }
            public void Stop() { running = false; try { listener.Stop(); } catch { } thread.Join(2000); }
            public void Dispose() { Stop(); }
        }

        // In-memory DMS stand-in for fast simulated-clock runs of DotFeedRunner.
        sealed class SimDms {
            public int PostCalls, GetCalls;
            public bool FailNext, ShownNext = true;
            public string LastKind = "", LastStatus = "";
            public Dictionary<string, object> LastScene;
            public DotPostResult Post(DotMatrixEndpoint ep, Dictionary<string, object> scene, int ms) {
                PostCalls++; LastScene = scene;
                LastKind = Convert.ToString(scene["kind"]);
                LastStatus = scene.ContainsKey("status") ? Convert.ToString(scene["status"]) : "";
                if (FailNext) { FailNext = false; return new DotPostResult { Ok = false, Error = "simulated offline" }; }
                bool shown = ShownNext;
                return new DotPostResult { Ok = true, Shown = shown, LegacyFallback = LastKind == "off" };
            }
            public Dictionary<string, object> Get(DotMatrixEndpoint ep, int ms) {
                GetCalls++; return LastScene ?? new Dictionary<string, object> { { "kind", "mood" } };
            }
        }

        static string InfoJson(int port, string token, int pid) {
            return Json(new Dictionary<string, object> { { "port", port }, { "token", token }, { "pid", pid } });
        }

        static void Main(string[] args) {
            string palettePath = args.Length > 0 ? args[0] : Path.Combine("integration", "palette.json");
            var ser = new JavaScriptSerializer();
            var palette = ser.DeserializeObject(File.ReadAllText(palettePath)) as Dictionary<string, object>;
            True(palette != null, "palette.json loads");
            Equal(Convert.ToString(palette["idle"]).ToUpperInvariant(), BrandPalette.IdleColor, "C# IdleColor matches palette.json");
            var clients = palette["clients"] as Dictionary<string, object>;
            var twelve = new HashSet<string>();
            foreach (var client in BrandPalette.Clients) {
                var states = clients[client] as Dictionary<string, object>;
                foreach (var state in new[] { "working", "waiting", "done" }) {
                    string expected = Convert.ToString(states[state]).ToUpperInvariant();
                    Equal(expected, BrandPalette.ColorFor(client, state), "BrandPalette " + client + "." + state);
                    Equal(expected, Convert.ToString(DotMatrixScene.For(state, client, false)["color"]), "DotMatrixScene color " + client + "." + state);
                    twelve.Add(expected);
                }
            }
            Equal(12, twelve.Count, "twelve distinct brand/state colours");
            True(BrandPalette.ColorFor("nobody", "working") == null, "unknown client has no palette colour");
            True(BrandPalette.ColorFor("codex", "off") == null, "unknown state has no palette colour");

            // Keys and scenes
            Equal("off", DotMatrixScene.Key("working", "claude", true), "night key");
            Equal("idle", DotMatrixScene.Key("idle", "claude", false), "idle ignores client");
            Equal("idle", DotMatrixScene.Key("bogus", "codex", false), "unknown state is idle");
            Equal("working/claude", DotMatrixScene.Key("working", "claude", false), "claude key");
            Equal("done/codex", DotMatrixScene.Key("done", "asst", false), "other clients count as codex");
            Equal("working/dsh", DotMatrixScene.Key("working", "dsh", false), "dsh key");
            Equal("working/antigravity", DotMatrixScene.Key("working", "antigravity", false), "antigravity key");
            Equal("{\"kind\":\"off\"}", Json(DotMatrixScene.For("working", "claude", true)), "night is explicit off scene");
            Equal("{\"kind\":\"status\",\"status\":\"idle\",\"color\":\"" + BrandPalette.IdleColor + "\"}", Json(DotMatrixScene.For("idle", "codex", false)), "idle carries explicit palette colour");
            Equal("{\"kind\":\"pixels\",\"frames\":[[]],\"palette\":{}}", Json(DotMatrixScene.LegacyNight()), "legacy night frame format");
            foreach (var state in new[] { "idle", "working", "waiting", "done" })
                foreach (var client in new[] { "codex", "claude", "dsh", "antigravity" })
                    True(!Json(DotMatrixScene.For(state, client, false)).Contains("null"), "no nulls for " + state + "/" + client);

            // agent-api.json parsing
            var ep = DotMatrixClient.ParseEndpoint("{\"port\":47321,\"token\":\"abc\",\"executable\":\"x\",\"args\":[],\"pid\":42}");
            Equal(47321, ep.Port, "port"); Equal("abc", ep.Token, "token"); Equal(42, ep.Pid, "pid");
            Equal("47321|abc|42", ep.Signature, "signature changes when the app restarts");
            Equal(0, DotMatrixClient.ParseEndpoint("{\"port\":1,\"token\":\"t\"}").Pid, "pid is optional");
            True(DotMatrixClient.ParseEndpoint("{\"token\":\"abc\"}") == null, "missing port");
            True(DotMatrixClient.ParseEndpoint("{\"port\":70000,\"token\":\"abc\"}") == null, "port out of range");
            True(DotMatrixClient.ParseEndpoint("{\"port\":47321,\"token\":\"\"}") == null, "empty token");
            True(DotMatrixClient.ParseEndpoint("{\"port\":47321,\"token\":5}") == null, "token must be text");
            True(DotMatrixClient.ParseEndpoint("[]") == null, "not an object");

            // Low-level HTTP
            var scene = DotMatrixScene.For("working", "claude", false);
            var panel = new FakePanel(200, "{\"success\":true,\"data\":{\"shown\":true,\"kind\":\"status\"},\"error\":null}");
            True(DotMatrixClient.PostScene(new DotMatrixEndpoint { Port = panel.Port, Token = "secret" }, scene, 1500), "PostScene shown");
            panel.Wait();
            Equal("POST /api/scene?source=hook", panel.RequestLine.Split(' ')[0] + " " + panel.RequestLine.Split(' ')[1], "PostScene target");
            Equal("secret", panel.Token, "token header"); Equal(Json(scene), panel.Body, "body is the scene");

            panel = new FakePanel(401, "{\"success\":false,\"data\":null,\"error\":\"missing or invalid token\"}");
            try { DotMatrixClient.PostScene(new DotMatrixEndpoint { Port = panel.Port, Token = "bad" }, scene, 1500); throw new Exception("401 must throw"); }
            catch (WebException) { count++; }
            panel.Wait();

            panel = new FakePanel(200, "{\"success\":true,\"data\":{\"connected\":true,\"live\":\"agent\",\"scene\":{\"kind\":\"status\",\"status\":\"done\"}}}");
            Equal("done", DotMatrixClient.GetScene(new DotMatrixEndpoint { Port = panel.Port, Token = "secret" }, 1500)["status"], "GetScene reads data.scene");
            panel.Wait();

            // Matches (legacy verify helper)
            Func<string, Dictionary<string, object>> S = text => ser.DeserializeObject(text) as Dictionary<string, object>;
            var claudeWorking = DotMatrixScene.For("working", "claude", false);
            True(DotMatrixScene.Matches(claudeWorking, S(Json(claudeWorking))), "same scene matches");
            True(!DotMatrixScene.Matches(claudeWorking, S(Json(DotMatrixScene.For("working", "codex", false)))), "other brand colour does not match");
            True(DotMatrixScene.Matches(DotMatrixScene.For("working", "claude", true), S("{\"kind\":\"off\"}")), "off matches off");
            True(!DotMatrixScene.Matches(DotMatrixScene.For("working", "claude", true), S(Json(DotMatrixScene.LegacyNight()))), "off does not match legacy pixels");
            True(DotMatrixScene.Matches(DotMatrixScene.LegacyNight(), S(Json(DotMatrixScene.LegacyNight()))), "legacy blank matches legacy blank");

            // PostFeed fallback for old DMS that rejects kind:"off" with HTTP 400
            using (var multi = new MultiFakeServer()) {
                multi.Enqueue(200, "{\"success\":true,\"data\":{\"shown\":true,\"kind\":\"off\"}}");
                var target = new DotMatrixEndpoint { Port = multi.Port, Token = "tok" };
                var okOff = DotMatrixClient.PostFeed(target, DotMatrixScene.For("idle", "", true), 1500);
                True(okOff.Ok && okOff.Shown && !okOff.LegacyFallback, "new DMS accepts off directly");
                Equal(1, multi.Count, "one request for supported off");
                Equal("{\"kind\":\"off\"}", multi.Bodies[0], "off body sent");

                multi.Enqueue(400, "{\"success\":false,\"data\":null,\"error\":\"kind must be status, mood, text or pixels\"}");
                multi.Enqueue(200, "{\"success\":true,\"data\":{\"shown\":true,\"kind\":\"pixels\"}}");
                var fb = DotMatrixClient.PostFeed(target, DotMatrixScene.For("idle", "", true), 1500);
                True(fb.Ok && fb.Shown && fb.LegacyFallback, "old DMS 400 triggers legacy blank fallback");
                Equal(3, multi.Count, "fallback made one extra request");
                Equal("{\"kind\":\"off\"}", multi.Bodies[1], "first tries explicit off");
                Equal(Json(DotMatrixScene.LegacyNight()), multi.Bodies[2], "fallback sends legacy blank");

                multi.Enqueue(400, "{\"success\":false,\"data\":null,\"error\":\"bad\"}");
                var badFeed = DotMatrixClient.PostFeed(target, scene, 1500);
                True(!badFeed.Ok, "non-off 400 reported as failure");
                Equal(4, multi.Count, "non-off 400 is not retried blindly");

                multi.Enqueue(200, "{\"success\":true,\"data\":{\"shown\":true}}");
                DotMatrixClient.PostFeed(target, scene, 1500);
                Equal("tok", multi.Tokens[multi.Count - 1], "token sent on PostFeed");
            }

            // Simulated clock: feed mode behaviour
            var sim = new SimDms();
            string currentInfo = InfoJson(47321, "tok1", 100);
            DateTime t0 = new DateTime(2026, 12, 24, 12, 0, 0);
            var feedRunner = new DotFeedRunner { ReadInfoJson = () => currentInfo, Post = sim.Post, GetScene = sim.Get };

            // 70 minutes (4200 s) constant working/codex: zero GETs, only heartbeats.
            for (int s = 0; s < 4200; s++) feedRunner.Tick("working", "codex", false, false, t0.AddSeconds(s));
            Equal(0, sim.GetCalls, "feed mode never calls GET /api/state over 70 minutes");
            True(sim.PostCalls >= 60 && sim.PostCalls <= 71, "feed mode over 70 minutes sends heartbeats only (" + sim.PostCalls + ")");

            // Night switch must POST off immediately (no waiting for heartbeat), and stay dark without spam.
            int beforeNight = sim.PostCalls;
            var nightInfo = feedRunner.Tick("working", "codex", true, false, t0.AddSeconds(4201));
            True(nightInfo.Posted && nightInfo.Accepted && sim.LastKind == "off", "night change pushes off immediately");
            int afterNight = sim.PostCalls;
            for (int s = 4202; s < 4260; s++) feedRunner.Tick("working", "codex", true, false, t0.AddSeconds(s));
            Equal(afterNight, sim.PostCalls, "night state does not re-POST until heartbeat");

            // DMS restart (new pid/token in agent-api.json): re-push within one InfoSeconds window, no GET.
            currentInfo = InfoJson(47321, "tok2", 101);
            int restartPosts = sim.PostCalls;
            int foundAt = -1;
            for (int s = 0; s < 10; s++) {
                var r = feedRunner.Tick("working", "codex", true, false, t0.AddSeconds(4261 + s));
                if (r.Posted) { foundAt = s; break; }
            }
            True(foundAt >= 0 && foundAt <= feedRunner.InfoSeconds, "DMS restart detected and re-pushed within " + feedRunner.InfoSeconds + "s (took " + foundAt + "s)");
            True(sim.PostCalls > restartPosts, "restart triggered a POST");
            Equal(0, sim.GetCalls, "still zero GETs after restart");

            // Failure backoff: fail 3 POSTs, expect attempts exactly 5s apart (0, 5, 10, 15).
            var sim2 = new SimDms(); int failsLeft = 3;
            var times = new List<double>(); double elapsed = 0;
            var backoffRunner = new DotFeedRunner {
                ReadInfoJson = () => InfoJson(47321, "tok", 1),
                GetScene = sim2.Get
            };
            backoffRunner.Post = (e, sc, ms) => {
                times.Add(elapsed);
                if (failsLeft-- > 0) return new DotPostResult { Ok = false, Error = "simulated timeout" };
                return new DotPostResult { Ok = true, Shown = true };
            };
            for (int s = 0; s < 30; s++) { elapsed = s; backoffRunner.Tick("working", "claude", false, false, t0.AddSeconds(s)); }
            Equal("0,5,10,15", string.Join(",", times.ConvertAll(x => ((int)x).ToString()).ToArray()), "feed failure retry backoff is exactly RetrySeconds");
            Equal(0, sim2.GetCalls, "backoff test never polls GET");

            // Legacy mode still verifies via GET and sends legacy blank night frame.
            var sim3 = new SimDms();
            var legacyRunner = new DotFeedRunner { ReadInfoJson = () => InfoJson(47321, "tok", 1), Post = sim3.Post, GetScene = sim3.Get };
            for (int s = 0; s < 60; s++) legacyRunner.Tick("working", "codex", s >= 30, true, t0.AddSeconds(s));
            True(sim3.GetCalls > 0, "legacy mode still verifies via GET /api/state");
            True(sim3.LastScene != null, "legacy mode posted scenes");

            // End-to-end over real HTTP with DotFeedRunner default Post delegate (real DotMatrixClient.PostFeed).
            using (var server = new MultiFakeServer()) {
                server.Enqueue(200, "{\"success\":true,\"data\":{\"shown\":true,\"kind\":\"status\"}}");
                server.Enqueue(400, "{\"success\":false,\"data\":null,\"error\":\"kind must be status, mood, text or pixels\"}");
                server.Enqueue(200, "{\"success\":true,\"data\":{\"shown\":true,\"kind\":\"pixels\"}}");
                var httpRunner = new DotFeedRunner { ReadInfoJson = () => InfoJson(server.Port, "http-tok", 77), TimeoutMs = 1500 };
                var r1 = httpRunner.Tick("working", "codex", false, false, t0);
                var r2 = httpRunner.Tick("working", "codex", true, false, t0.AddSeconds(1));
                True(r1.Accepted, "HTTP runner accepted working");
                True(r2.Accepted, "HTTP runner night off fell back and accepted");
                Thread.Sleep(100); // let server record the final write
                Equal(3, server.Count, "HTTP runner made 3 POSTs (working, off, fallback) and zero GETs");
                foreach (var p in server.Paths) Equal("POST /api/scene?source=hook", p, "only feed POST path used");
                foreach (var t in server.Tokens) Equal("http-tok", t, "token on every HTTP runner request");
            }

            Console.WriteLine(count + " dot-matrix assertions passed.");
        }
    }
}