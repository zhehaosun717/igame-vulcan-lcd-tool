using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GpuLcd {
    partial class MainForm {
        // Third output of the merged assistant state, next to the LCD and SignalRGB: the iDotMatrix panel
        // driven by Dot Matrix Studio. Only HTTP to 127.0.0.1; never touches this tool's serial port.
        // Scheduling lives in DotFeedRunner (unit-tested offline); this partial only binds UI and threads.
        const int DotExitTimeoutMs = 800;
        CheckBox chkDotMatrix;
        readonly Label dotStatus = new Label { Text = "点阵屏：等待" };
        readonly DotFeedRunner dotRunner = new DotFeedRunner();
        bool dotBusy;

        void AddDotMatrixControls(FlowLayoutPanel flow) {
            var dot = new CheckBox { Text = "同步到 Dot Matrix Studio 点阵屏", AutoSize = true, Checked = linkCfg.DotMatrix };
            dot.CheckedChanged += (s, e) => {
                linkCfg.DotMatrix = dot.Checked; SaveLinks();
                if (!dot.Checked) ReleaseDotMatrix(false);
                TickLinks();
            };
            chkDotMatrix = dot; flow.Controls.Add(dot);
        }

        // Leaves the feed neutral when we stop driving it (switch turned off, or the tool exits).
        void ReleaseDotMatrix(bool waitForIt) {
            bool night = linkCfg.NightMode, legacy = linkCfg.DotMatrixLegacyMode;
            var send = Task.Run(() => { try { dotRunner.Release(night, DotExitTimeoutMs, legacy); } catch { } });
            if (waitForIt) send.Wait(DotExitTimeoutMs + 200);
        }

        // Called from TickLinks once a second. DotFeedRunner decides whether this tick actually sends
        // (state change, restart, heartbeat, or legacy polling when DotMatrixLegacyMode is enabled).
        void TickDotMatrix(string state, string client, DateTime now) {
            if (!linkCfg.DotMatrix) { dotStatus.Text = "点阵屏：同步未开启"; return; }
            if (dotBusy) return;
            bool night = linkCfg.NightMode, legacy = linkCfg.DotMatrixLegacyMode;
            dotBusy = true;
            Task.Run(() => {
                DotTickInfo info;
                try { info = dotRunner.Tick(state, client, night, legacy, now); }
                catch (Exception ex) { info = new DotTickInfo { Message = "点阵屏：错误 " + ex.Message }; }
                try {
                    BeginInvoke(new Action(() => {
                        dotBusy = false;
                        dotStatus.Text = info.Message;
                    }));
                } catch { }
            });
        }
    }
}
