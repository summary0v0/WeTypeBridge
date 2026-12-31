using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace WeTypeBridge {
    // Only created after an explicit request to open settings.
    internal sealed class SettingsWindow : Form {
        readonly Bridge bridge;
        readonly Label state, result;
        readonly Button pause;
        readonly CheckBox login, automatic, prepare, direct;
        readonly Color muted = Color.FromArgb(76, 91, 110);
        readonly Color blue = Color.FromArgb(27, 87, 188);
        readonly Font titleFont, bodyFont, hintFont;
        readonly Icon appIcon;

        internal SettingsWindow(Bridge controller) {
            bridge = controller;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            titleFont = new Font("Microsoft YaHei UI", 15F, FontStyle.Bold);
            bodyFont = new Font("Microsoft YaHei UI", 10F);
            hintFont = new Font("Microsoft YaHei UI", 9F);
            Font = bodyFont;
            Text = "WeTypeBridge 4.1  ·  设置";
            appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = appIcon;
            BackColor = Color.White;
            ForeColor = Color.FromArgb(27, 39, 55);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            ClientSize = new Size(566, 492);
            Write("微信语音输入", 24, 16, 350, 36, titleFont, ForeColor);
            state = Write("", 384, 17, 158, 34, bodyFont, blue);
            state.TextAlign = ContentAlignment.MiddleRight;
            Write("在 Codex 空聊天框按左 Ctrl + 左 Alt + 1 开始语音，再按一次结束。",
                  25, 52, 524, 25, hintFont, muted);
            Line(90);

            login = Option("Windows 登录时启动", 106, false);
            var loginHint = Write("登录后在后台运行，不显示窗口或托盘图标。", 48, 133, 499, 22, hintFont, muted);
            try {
                login.Checked = Login.Enabled();
            } catch (InvalidOperationException) {
                login.Enabled = false;
                loginHint.Text = "启动项指向其他程序或版本，请先检查 shell:startup 中的同名快捷方式。";
            } catch (Exception) {
                login.Enabled = false;
                loginHint.Text = "无法读取当前用户的启动目录，其他功能仍可使用。";
            }
            login.Click += ChangeLogin;
            automatic = Option("原快捷键自动补位", 166, bridge.Automatic);
            Write("语音开始时自动输入并选中一个空格，让转写结果替换它。", 48, 193, 499, 22, hintFont, muted);
            prepare = Option("备用键只选中空格", 226, bridge.PrepareOnly);
            Write("按 Ctrl + Alt + 4 后自行启动语音。未勾选时，助手会接着触发原快捷键。",
                  48, 253, 499, 22, hintFont, muted);
            automatic.Click += SaveOptions;
            prepare.Click += SaveOptions;
            direct = Option("简易模式（仅本次运行）", 286, bridge.Direct);
            Write("仅对 Ctrl + Alt + 4 生效。跳过聊天框和内容检查，可能覆盖选中文字。",
                  48, 313, 499, 22, hintFont, muted);
            direct.Click += ChangeDirect;
            Line(351);

            result = Write("", 25, 361, 520, 26, hintFont, muted);
            Write("关闭窗口后助手继续运行。双击同一个 EXE 可再次打开设置。",
                  25, 388, 520, 24, hintFont, muted);
            pause = MakeButton("暂停适配", 24, (s,e) => bridge.SetPaused(!bridge.Paused));
            MakeButton("诊断记录", 148, ShowLog);
            MakeButton("退出助手", 272, (s,e) => Application.ExitThread());
            var done = MakeButton("完成", 428, (s,e) => Close());
            done.BackColor = blue;
            done.ForeColor = Color.White;
            done.FlatAppearance.BorderSize = 0;
            done.FlatAppearance.MouseOverBackColor = Color.FromArgb(18, 69, 158);
            CancelButton = done;
            AcceptButton = done;
            UpdateStatus();
            ResumeLayout(true);
        }

        void Line(int y) {
            Controls.Add(new Panel { BackColor = Color.FromArgb(226, 232, 240), Bounds = new Rectangle(24,y,518,1) });
        }
        Label Write(string text, int x, int y, int width, int height, Font font, Color color) {
            var label = new Label {
                Text = text, Bounds = new Rectangle(x,y,width,height), Font = font, ForeColor = color,
                TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, UseMnemonic = false
            };
            Controls.Add(label);
            return label;
        }
        CheckBox Option(string text, int y, bool value) {
            var box = new CheckBox { Text = text, Bounds = new Rectangle(28,y,508,26), Checked = value };
            Controls.Add(box);
            return box;
        }
        Button MakeButton(string text, int x, EventHandler click) {
            var button = new Button {
                Text = text, Bounds = new Rectangle(x,430,114,38), FlatStyle = FlatStyle.Flat,
                BackColor = Color.White, UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = Color.FromArgb(205, 215, 227);
            button.Click += click;
            Controls.Add(button);
            return button;
        }
        void ChangeLogin(object sender, EventArgs e) {
            try {
                Login.Change(login.Checked);
                bridge.Notice(login.Checked ? "已开启登录时静默启动" : "已关闭登录时启动");
            } catch (Exception) {
                login.Checked = !login.Checked;
                bridge.Notice("未能更改启动项，请检查 shell:startup 中的 WeTypeBridge-Codex.lnk");
            }
        }
        void SaveOptions(object sender, EventArgs e) {
            bridge.SetOptions(automatic.Checked, prepare.Checked);
        }
        void ChangeDirect(object sender, EventArgs e) {
            if (direct.Checked && MessageBox.Show(this,
                "在 Codex 内使用备用键时，助手将不再检查光标位置和输入框内容，可能覆盖选中的文字。仅在确认是空聊天框时使用。\n\n本次运行启用简易模式吗？",
                "简易模式", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                direct.Checked = false;
            bridge.Direct = direct.Checked;
            bridge.Notice(bridge.Direct ? "备用键已开启简易模式" : "备用键已恢复聊天框检查");
        }
        void ShowLog(object sender, EventArgs e) {
            string text;
            try {
                var lines = File.ReadAllLines(Log.FileName);
                int count = Math.Min(8, lines.Length);
                text = count == 0 ? "暂无记录" : String.Join(Environment.NewLine, lines, lines.Length - count, count);
            } catch (IOException) {
                text = "暂时无法读取记录。";
            } catch (UnauthorizedAccessException) {
                text = "没有读取权限。";
            }
            MessageBox.Show(this, text + "\n\n" + Log.FileName, "最近的诊断记录", MessageBoxButtons.OK);
        }
        internal void UpdateStatus() {
            state.Text = bridge.Paused ? "已暂停" : "运行中";
            state.ForeColor = bridge.Paused ? muted : Color.FromArgb(6, 121, 87);
            pause.Text = bridge.Paused ? "恢复适配" : "暂停适配";
            result.Text = "最近结果    " + bridge.Status;
        }
        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if (disposing) {
                if (appIcon != null) appIcon.Dispose();
                titleFont.Dispose();
                bodyFont.Dispose();
                hintFont.Dispose();
            }
        }
    }
}
