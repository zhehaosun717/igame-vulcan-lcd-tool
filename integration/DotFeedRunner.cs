using System;
using System.Collections.Generic;
using System.IO;

namespace GpuLcd {
    // Result of one DotFeedRunner.Tick: status text for the UI plus what network traffic it performed.
    public sealed class DotTickInfo {
        public string Message = "", Key = "";
        public bool Posted, Verified, Accepted;
    }

    // Decides when GpuLcd talks to Dot Matrix Studio. No WinForms and no direct file/HTTP calls of its own:
    // every side effect goes through the injectable delegates below so offline tests can replay hours of
    // simulated time against a fake DMS and count exact requests.
    //
    // Feed mode (default, DotMatrixLegacyMode=false): GpuLcd is just one status feed into an independent panel.
    //   - POST immediately when the desired scene changes; retry after RetrySeconds if not accepted/failed.
    //   - POST a keep-alive every HeartbeatSeconds (and immediately when agent-api.json shows a DMS restart).
    //   - Never polls GET /api/state and never tries to overwrite the user's local GIF/mirror/clock choices.
    // Legacy mode (DotMatrixLegacyMode=true): reproduces the old 15s GET verify + 2s retry bridge verbatim.
    public sealed class DotFeedRunner {
        public int InfoSeconds = 5;
        public int RetrySeconds = 5;
        public int HeartbeatSeconds = 60;
        public int LegacyRetrySeconds = 2;
        public int LegacyVerifySeconds = 15;
        public int TimeoutMs = 1500;

        public Func<string> ReadInfoJson;
        public Func<DotMatrixEndpoint, Dictionary<string, object>, int, DotPostResult> Post;
        public Func<DotMatrixEndpoint, int, Dictionary<string, object>> GetScene;

        DotMatrixEndpoint endpoint;
        string endpointSig = "", appliedKey = "", attemptedKey = "";
        DateTime lastInfoRead = DateTime.MinValue, lastAttemptAt = DateTime.MinValue, lastVerify = DateTime.MinValue, lastHeartbeatAt = DateTime.MinValue;
        readonly object sync = new object();

        public DotFeedRunner() {
            ReadInfoJson = () => { try { return File.Exists(InfoPath) ? File.ReadAllText(InfoPath) : null; } catch { return null; } };
            Post = (ep, scene, ms) => DotMatrixClient.PostFeed(ep, scene, ms);
            GetScene = (ep, ms) => DotMatrixClient.GetScene(ep, ms);
        }

        public static string InfoPath {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Dot Matrix Studio", "agent-api.json"); }
        }

        public static string DescribeKey(string key) {
            if (key == "off") return "熄灭";
            if (key == "idle") return "空闲";
            var parts = key.Split('/');
            string state = parts[0] == "working" ? "工作中" : parts[0] == "waiting" ? "等待授权" : "本轮结束";
            string who = parts.Length > 1 && parts[1] == "claude" ? "Claude Code" : parts.Length > 1 && parts[1] == "dsh" ? "DeepSeek Harness" : parts.Length > 1 && parts[1] == "antigravity" ? "Antigravity" : "Codex";
            return who + " / " + state;
        }

        public DotTickInfo Tick(string state, string client, bool night, bool legacyMode, DateTime now) {
            lock (sync) {
                var info = new DotTickInfo();
                string key = DotMatrixScene.Key(state, client, night);
                info.Key = key;
                bool refreshed = false;
                if ((now - lastInfoRead).TotalSeconds >= InfoSeconds || lastInfoRead == DateTime.MinValue) {
                    lastInfoRead = now; refreshed = true;
                    string raw = null;
                    try { raw = ReadInfoJson(); } catch { raw = null; }
                    var next = raw == null ? null : DotMatrixClient.ParseEndpoint(raw);
                    if (next == null) {
                        endpoint = null; endpointSig = ""; appliedKey = ""; attemptedKey = "";
                        info.Message = "点阵屏：Dot Matrix Studio 未运行";
                        return info;
                    }
                    string sig = next.Signature;
                    if (sig != endpointSig) {
                        // New DMS process (or restarted token/port): it knows nothing of our feed yet, so push at once.
                        endpointSig = sig; appliedKey = ""; attemptedKey = ""; lastAttemptAt = DateTime.MinValue;
                    }
                    endpoint = next;
                }
                if (endpoint == null) {
                    info.Message = "点阵屏：Dot Matrix Studio 未运行";
                    return info;
                }

                if (legacyMode) return LegacyTick(state, client, night, key, now, refreshed);
                return FeedTick(state, client, night, key, now);
            }
        }

        DotTickInfo FeedTick(string state, string client, bool night, string key, DateTime now) {
            var info = new DotTickInfo { Key = key };
            bool needPost;
            if (key != appliedKey) needPost = key != attemptedKey || (now - lastAttemptAt).TotalSeconds >= RetrySeconds;
            else needPost = (now - lastHeartbeatAt).TotalSeconds >= HeartbeatSeconds;
            if (!needPost) {
                info.Message = "点阵屏：" + DescribeKey(key) + (key == appliedKey ? "　已同步" : "　待重试");
                return info;
            }
            lastAttemptAt = now; attemptedKey = key; info.Posted = true;
            var scene = DotMatrixScene.For(state, client, night);
            var res = Post(endpoint, scene, TimeoutMs);
            if (res.Ok && res.Shown) {
                appliedKey = key; lastHeartbeatAt = now; info.Accepted = true;
                info.Message = "点阵屏：" + DescribeKey(key) + (res.LegacyFallback ? "　已熄灯（兼容帧）" : "　已同步");
            } else if (res.Ok) {
                appliedKey = "";
                info.Message = "点阵屏：" + DescribeKey(key) + "　已推送，目标屏暂未显示（本地画面占用中）";
            } else {
                appliedKey = "";
                info.Message = "点阵屏：" + DescribeKey(key) + "　发送失败：" + res.Error;
            }
            return info;
        }

        DotTickInfo LegacyTick(string state, string client, bool night, string key, DateTime now, bool refreshed) {
            var info = new DotTickInfo { Key = key };
            bool send = key != appliedKey && (now - lastAttemptAt).TotalSeconds >= LegacyRetrySeconds;
            bool verify = !send && key == appliedKey && (now - lastVerify).TotalSeconds >= LegacyVerifySeconds;
            if (!refreshed && !send && !verify) { info.Message = "点阵屏：" + DescribeKey(key); return info; }
            var scene = night ? DotMatrixScene.LegacyNight() : DotMatrixScene.For(state, client, night);
            if (send) {
                lastAttemptAt = now; info.Posted = true;
                var res = Post(endpoint, scene, TimeoutMs);
                if (res.Ok && res.Shown) {
                    appliedKey = key; info.Accepted = true;
                    info.Message = "点阵屏：" + DescribeKey(key) + "　已显示";
                } else {
                    appliedKey = "";
                    info.Message = "点阵屏：" + DescribeKey(key) + (res.Ok ? "　agent 画面占用中，稍后重发" : "　发送失败：" + res.Error);
                }
            } else if (verify) {
                lastVerify = now; info.Verified = true;
                bool mismatch = false; string result = "";
                try { mismatch = !DotMatrixScene.Matches(scene, GetScene(endpoint, TimeoutMs)); }
                catch (Exception ex) { result = "读取状态失败：" + ex.Message; }
                if (mismatch) { appliedKey = ""; lastAttemptAt = DateTime.MinValue; }
                info.Message = "点阵屏：" + DescribeKey(key) + "　" + (mismatch ? "检测到他方画面，准备恢复" : result != "" ? result : "校验一致");
            } else {
                info.Message = "点阵屏：" + DescribeKey(key);
            }
            return info;
        }

        // Leaves the feed neutral when we stop driving it (toggle off or app exit).
        public void Release(bool night, int timeoutMs, bool legacyMode) {
            lock (sync) {
                var target = endpoint;
                if (target == null || appliedKey == "") return;
                var scene = legacyMode && night ? DotMatrixScene.LegacyNight() : DotMatrixScene.For("idle", "", night);
                try { Post(target, scene, timeoutMs); } catch { }
                appliedKey = ""; attemptedKey = "";
            }
        }
    }
}
