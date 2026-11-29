using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace TpmtSetup
{
    internal sealed class InstallerForm : Form
    {
        private const int ContentWidth = 564;

        private readonly SetupLog _log;
        private readonly InstallOptions _options = new InstallOptions();
        private readonly List<Panel> _pages = new List<Panel>();

        private StepSidebar _sidebar;
        private Panel _contentHost;
        private RoundedButton _btnNext;
        private RoundedButton _btnBack;
        private Label _lblFooterNote;

        private RoundedTextField _txtPath;
        private ToggleSwitch _chkDesktop;
        private ToggleSwitch _chkService;
        private ToggleSwitch _chkLaunch;
        private AppleCheckBox _chkLicense;
        private NoticeBar _noticeInstalled;
        private Label _lblOptionsNote;
        private Label _lblOptionsHint;

        private AppleProgressBar _progress;
        private Label _lblStage;
        private Label _lblPercent;
        private TextBox _txtLog;
        private CardPanel _logCard;
        private NoticeBar _progressHint;
        private LinkLabel _lnkDetails;

        private Label _lblFinishPath;
        private Label _lblFinishService;
        private Label _lblFinishVersion;
        private Label _lblFinishWarnings;
        private ToggleSwitch _chkFinishLaunch;

        private int _step;
        private bool _installing;
        private bool _cancelRequested;
        private bool _failed;
        private bool _succeeded;
        private bool _launchAfter;
        private bool _removePartialOnCancel;
        private bool _allowClose;
        private bool _logExpanded;

        public InstallerForm(SetupLog log)
        {
            _log = log;
            SuspendLayout();

            Text = "TPMT 安装程序";
            ClientSize = new Size(900, 620);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = Theme.UiFont(9.5F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            KeyPreview = true;
            Icon = Branding.AppIcon();

            _sidebar = new StepSidebar();

            Panel right = new Panel();
            right.Dock = DockStyle.Fill;
            right.BackColor = Color.White;

            _contentHost = new Panel();
            _contentHost.Dock = DockStyle.Fill;
            _contentHost.BackColor = Color.White;
            _contentHost.Padding = new Padding(48, 36, 48, 12);
            right.Controls.Add(_contentHost);

            Panel footer = new Panel();
            footer.Dock = DockStyle.Bottom;
            footer.Height = 76;
            footer.BackColor = Color.White;
            footer.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Separator)) e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            right.Controls.Add(footer);

            Controls.Add(right);
            Controls.Add(_sidebar);

            BuildFooter(footer);
            BuildWelcomePage();
            BuildLicensePage();
            BuildOptionsPage();
            BuildProgressPage();
            BuildFinishPage();

            _txtPath.Text = AppInfo.IsInstalled && !string.IsNullOrEmpty(AppInfo.InstalledDir)
                ? AppInfo.InstalledDir
                : AppInfo.DefaultInstallDir;

            if (AppInfo.IsInstalled)
            {
                _noticeInstalled.Message = "检测到已安装的 " + AppInfo.ProductName + " " +
                                           (AppInfo.InstalledVersion ?? AppInfo.Version) +
                                           "，将覆盖升级并保留现有设置。";
                _noticeInstalled.Visible = true;
                _lblOptionsNote.Location = new Point(0, 442);
                _lblOptionsHint.Location = new Point(0, 466);
            }

            AcceptButton = _btnNext;
            Go(0);

            ResumeLayout(false);
            PerformLayout();
        }

        #region layout helpers

        private void BuildFooter(Panel footer)
        {
            _lblFooterNote = new Label();
            _lblFooterNote.Text = "© 2026 TPMT Project · MIT License";
            _lblFooterNote.Font = Theme.UiFont(8.5F);
            _lblFooterNote.ForeColor = Theme.Tertiary;
            _lblFooterNote.AutoSize = true;
            _lblFooterNote.Location = new Point(48, 31);
            _lblFooterNote.BackColor = Color.White;
            footer.Controls.Add(_lblFooterNote);

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Right;
            flow.Width = 286;
            flow.FlowDirection = FlowDirection.RightToLeft;
            flow.WrapContents = false;
            flow.BackColor = Color.Transparent;
            flow.Padding = new Padding(0, 18, 48, 0);
            footer.Controls.Add(flow);

            _btnNext = new RoundedButton();
            _btnNext.Kind = ButtonKind.Primary;
            _btnNext.Text = "继续";
            _btnNext.Size = new Size(120, 40);
            _btnNext.Margin = new Padding(0);
            _btnNext.Click += delegate { OnNext(); };
            flow.Controls.Add(_btnNext);

            _btnBack = new RoundedButton();
            _btnBack.Kind = ButtonKind.Secondary;
            _btnBack.Text = "返回";
            _btnBack.Size = new Size(100, 40);
            _btnBack.Margin = new Padding(10, 0, 0, 0);
            _btnBack.Visible = false;
            _btnBack.Click += delegate { OnBack(); };
            flow.Controls.Add(_btnBack);
        }

        private Panel CreatePage()
        {
            Panel page = new Panel();
            page.Dock = DockStyle.Fill;
            page.BackColor = Color.White;
            page.Visible = false;
            _contentHost.Controls.Add(page);
            _pages.Add(page);
            return page;
        }

        private Label AddText(Control parent, string text, Font font, Color color, int x, int y, int maxWidth)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.AutoSize = true;
            label.MaximumSize = new Size(maxWidth, 0);
            label.Location = new Point(x, y);
            label.BackColor = parent.BackColor;
            parent.Controls.Add(label);
            return label;
        }

        private Label AddFixed(Control parent, string text, Font font, Color color, int x, int y, int width,
            int height, ContentAlignment align, bool ellipsis)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.AutoSize = false;
            label.Size = new Size(width, height);
            label.Location = new Point(x, y);
            label.TextAlign = align;
            label.AutoEllipsis = ellipsis;
            label.BackColor = parent.BackColor;
            parent.Controls.Add(label);
            return label;
        }

        private void AddEyebrow(Panel page, int number)
        {
            AddText(page, "第 " + number + " 步，共 5 步", Theme.UiFont(8.5F, FontStyle.Bold), Theme.Secondary, 0, 0, ContentWidth);
        }

        private void AddTitle(Panel page, string text)
        {
            AddText(page, text, Theme.UiFont(24F, FontStyle.Bold), Theme.Text, 0, 20, ContentWidth);
        }

        private void AddSubtitle(Panel page, string text)
        {
            AddText(page, text, Theme.UiFont(10.5F), Theme.Secondary, 0, 68, ContentWidth);
        }

        private void AddSectionLabel(Control parent, string text, int y)
        {
            AddText(parent, text, Theme.UiFont(10F, FontStyle.Bold), Theme.Text, 0, y, ContentWidth);
        }

        private LinkLabel AddLink(Control parent, string text, int x, int y, int width, bool centered)
        {
            LinkLabel link = new LinkLabel();
            link.Text = text;
            link.Font = Theme.UiFont(9.5F);
            link.LinkColor = Theme.Accent;
            link.ActiveLinkColor = Theme.AccentHover;
            link.VisitedLinkColor = Theme.Accent;
            link.LinkBehavior = LinkBehavior.HoverUnderline;
            link.BackColor = parent.BackColor;
            if (centered)
            {
                link.AutoSize = false;
                link.Size = new Size(width, 20);
                link.TextAlign = ContentAlignment.MiddleCenter;
            }
            else
            {
                link.AutoSize = true;
            }
            link.Location = new Point(x, y);
            link.LinkClicked += delegate
            {
                try
                {
                    Process.Start(new ProcessStartInfo(AppInfo.Homepage) { UseShellExecute = true });
                }
                catch
                {
                }
            };
            parent.Controls.Add(link);
            return link;
        }

        private void BuildWelcomePage()
        {
            Panel page = CreatePage();

            PictureBox logo = new PictureBox();
            logo.Image = Branding.Logo;
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.Location = new Point(0, 0);
            logo.Size = new Size(76, 76);
            logo.BackColor = Color.White;
            page.Controls.Add(logo);

            AddText(page, "TPMT 安装程序", Theme.UiFont(8.5F, FontStyle.Bold), Theme.Secondary, 98, 2, 466);
            AddText(page, "TPMT 权限管理工具", Theme.UiFont(24F, FontStyle.Bold), Theme.Text, 98, 18, 466);
            AddText(page, "Trantor Permission Management Tool · 版本 " + AppInfo.Version,
                Theme.UiFont(10.5F), Theme.Secondary, 98, 64, 466);

            AddText(page,
                "用与 NSudo 相同的方式复制高权限令牌，以 TrustedInstaller、SYSTEM 或任意进程身份运行程序，并精确管理文件访问权限。",
                Theme.UiFont(10.5F), Theme.Secondary, 0, 100, ContentWidth);

            CardPanel features = new CardPanel();
            features.Location = new Point(0, 150);
            features.Size = new Size(ContentWidth, 196);
            page.Controls.Add(features);

            features.Controls.Add(new FeatureRow(FeatureKind.Shield, "以 TrustedInstaller / SYSTEM 身份启动程序")
            {
                Location = new Point(20, 10),
                Width = ContentWidth - 40
            });
            features.Controls.Add(new FeatureRow(FeatureKind.Folder, "精确设置文件与文件夹的访问权限")
            {
                Location = new Point(20, 52),
                Width = ContentWidth - 40
            });
            features.Controls.Add(new FeatureRow(FeatureKind.Bolt, "LocalSystem 常驻代理，关闭界面后仍可提权")
            {
                Location = new Point(20, 94),
                Width = ContentWidth - 40
            });
            features.Controls.Add(new FeatureRow(FeatureKind.Document, "记录令牌、命令行与退出码，操作可追溯")
            {
                Location = new Point(20, 136),
                Width = ContentWidth - 40
            });

            AddText(page, "安装需要管理员权限 · 已内置 .NET 8 运行时，无需另行安装。",
                Theme.UiFont(9F), Theme.Tertiary, 0, 362, ContentWidth);
            AddLink(page, "项目主页  " + AppInfo.Homepage, 0, 388, ContentWidth, false);
            AddText(page, "系统要求：Windows 10 1809+ / Windows 11 · x64",
                Theme.UiFont(9F), Theme.Tertiary, 0, 414, ContentWidth);
        }

        private void BuildLicensePage()
        {
            Panel page = CreatePage();
            AddEyebrow(page, 2);
            AddTitle(page, "许可协议");
            AddSubtitle(page, "TPMT 以 MIT 许可证开源发布。请阅读以下条款后继续。");

            CardPanel card = new CardPanel();
            card.Location = new Point(0, 96);
            card.Size = new Size(ContentWidth, 312);
            page.Controls.Add(card);

            TextBox text = new TextBox();
            text.Location = new Point(20, 18);
            text.Size = new Size(ContentWidth - 40, 276);
            text.Multiline = true;
            text.ReadOnly = true;
            text.WordWrap = true;
            text.ScrollBars = ScrollBars.Vertical;
            text.BorderStyle = BorderStyle.None;
            text.BackColor = Color.White;
            text.ForeColor = Theme.Text;
            text.Font = Theme.UiFont(10F);
            text.Text = LicenseText();
            card.Controls.Add(text);

            AddFixed(page, "滚动文本框查看完整条款", Theme.UiFont(8.5F), Theme.Tertiary,
                0, 414, ContentWidth, 14, ContentAlignment.MiddleRight, false);

            _chkLicense = new AppleCheckBox();
            _chkLicense.Text = "我已阅读并同意 MIT 许可证条款";
            _chkLicense.Location = new Point(0, 432);
            _chkLicense.Checked = true;
            _chkLicense.AccessibleName = "我已阅读并同意 MIT 许可证条款";
            page.Controls.Add(_chkLicense);
        }

        private static string LicenseText()
        {
            string[] lines = new string[]
            {
                "MIT License",
                "",
                "Copyright (c) 2026 TPMT Project",
                "",
                @"Permission is hereby granted, free of charge, to any person obtaining a copy",
                @"of this software and associated documentation files (the ""Software""), to deal",
                @"in the Software without restriction, including without limitation the rights",
                @"to use, copy, modify, merge, publish, distribute, sublicense, and/or sell",
                @"copies of the Software, and to permit persons to whom the Software is",
                @"furnished to do so, subject to the following conditions:",
                "",
                @"The above copyright notice and this permission notice shall be included in all",
                @"copies or substantial portions of the Software.",
                "",
                @"THE SOFTWARE IS PROVIDED ""AS IS"", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR",
                @"IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,",
                @"FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE",
                @"AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER",
                @"LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,",
                @"OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE",
                @"SOFTWARE.",
                "",
                "────────────────────────────",
                "",
                "中文说明：你可以自由使用、修改和再分发本软件，但需保留版权声明与许可声明。",
                "本软件按“现状”提供，作者不对使用后果承担责任。TPMT 具有极高系统权限，",
                "请仅在你信任的环境中安装和使用。"
            };
            return string.Join(Environment.NewLine, lines);
        }

        private void BuildOptionsPage()
        {
            Panel page = CreatePage();
            AddEyebrow(page, 3);
            AddTitle(page, "安装选项");
            AddSubtitle(page, "选择 TPMT 的安装位置与附加选项。");
            AddSectionLabel(page, "安装位置", 96);

            _txtPath = new RoundedTextField();
            _txtPath.Location = new Point(0, 118);
            _txtPath.Size = new Size(424, 44);
            _txtPath.Text = AppInfo.DefaultInstallDir;
            _txtPath.Inner.AccessibleName = "安装位置";
            page.Controls.Add(_txtPath);

            RoundedButton browse = new RoundedButton();
            browse.Kind = ButtonKind.Secondary;
            browse.Text = "选择…";
            browse.Size = new Size(128, 44);
            browse.Location = new Point(436, 118);
            browse.AccessibleName = "选择安装位置";
            browse.Click += delegate
            {
                using (FolderBrowserDialog dialog = new FolderBrowserDialog())
                {
                    dialog.Description = "选择 TPMT 安装位置";
                    dialog.ShowNewFolderButton = true;
                    string candidate = _txtPath.Text.Trim();
                    if (Directory.Exists(candidate)) dialog.SelectedPath = candidate;
                    if (dialog.ShowDialog(this) == DialogResult.OK) _txtPath.Text = dialog.SelectedPath;
                }
            };
            page.Controls.Add(browse);

            CardPanel card = new CardPanel();
            card.Location = new Point(0, 184);
            card.Size = new Size(ContentWidth, 192);
            page.Controls.Add(card);

            _chkDesktop = new ToggleSwitch();
            _chkDesktop.Checked = true;
            AddOptionRow(card, 8, 56, "创建桌面快捷方式", "在桌面放置 TPMT 图标", _chkDesktop, null);

            _chkService = new ToggleSwitch();
            _chkService.Checked = true;
            AddOptionRow(card, 66, 60, "安装常驻代理服务", "以 LocalSystem 运行，用于 TrustedInstaller / SYSTEM 提权",
                _chkService, "推荐");

            _chkLaunch = new ToggleSwitch();
            _chkLaunch.Checked = true;
            AddOptionRow(card, 128, 56, "安装完成后启动 TPMT", "安装结束后自动打开主程序", _chkLaunch, null);

            _noticeInstalled = new NoticeBar();
            _noticeInstalled.Tone = NoticeTone.Warning;
            _noticeInstalled.Message = "检测到已安装的版本，将覆盖升级。";
            _noticeInstalled.Location = new Point(0, 390);
            _noticeInstalled.Size = new Size(ContentWidth, 40);
            _noticeInstalled.Visible = false;
            _noticeInstalled.AccessibleName = "已安装提示";
            page.Controls.Add(_noticeInstalled);

            _lblOptionsNote = AddText(page, "需要约 160 MB 磁盘空间 · 默认安装到 " + AppInfo.DefaultInstallDir,
                Theme.UiFont(9F), Theme.Tertiary, 0, 392, ContentWidth);
            _lblOptionsHint = AddText(page, "安装程序会创建开始菜单快捷方式，并注册标准卸载项。",
                Theme.UiFont(8.5F), Theme.Tertiary, 0, 416, ContentWidth);
        }

        private void AddOptionRow(CardPanel card, int y, int height, string title, string subtitle,
            ToggleSwitch toggle, string badgeText)
        {
            Font titleFont = Theme.UiFont(10.5F, FontStyle.Bold);
            AddText(card, title, titleFont, Theme.Text, 20, y + 8, 400);

            if (!string.IsNullOrEmpty(badgeText))
            {
                int titleWidth = TextRenderer.MeasureText(title, titleFont).Width;
                TagBadge badge = new TagBadge();
                badge.Text = badgeText;
                badge.Location = new Point(20 + titleWidth + 12, y + 9);
                badge.AccessibleName = badgeText;
                card.Controls.Add(badge);
            }

            AddText(card, subtitle, Theme.UiFont(9F), Theme.Secondary, 20, y + 29, 420);

            toggle.Location = new Point(card.Width - 20 - toggle.Width, y + (height - toggle.Height) / 2);
            toggle.AccessibleName = title;
            card.Controls.Add(toggle);

            if (y + height < card.Height - 12)
            {
                Panel separator = new Panel();
                separator.BackColor = Theme.Separator;
                separator.Location = new Point(20, y + height);
                separator.Size = new Size(card.Width - 40, 1);
                card.Controls.Add(separator);
            }
        }

        private void BuildProgressPage()
        {
            Panel page = CreatePage();
            AddEyebrow(page, 4);
            AddTitle(page, "正在安装");
            AddSubtitle(page, "正在释放程序文件并配置系统。");

            _lblStage = AddFixed(page, "准备中…", Theme.UiFont(10.5F), Theme.Secondary, 0, 96,
                ContentWidth, 20, ContentAlignment.MiddleLeft, true);

            _progress = new AppleProgressBar();
            _progress.Location = new Point(0, 124);
            _progress.Size = new Size(ContentWidth, 6);
            page.Controls.Add(_progress);

            _lblPercent = AddFixed(page, "0%", Theme.UiFont(9F), Theme.Tertiary, 0, 136,
                ContentWidth, 16, ContentAlignment.TopRight, false);

            _lnkDetails = new LinkLabel();
            _lnkDetails.Text = "\u25B8 显示详细信息";
            _lnkDetails.Font = Theme.UiFont(9.5F);
            _lnkDetails.LinkColor = Theme.Accent;
            _lnkDetails.ActiveLinkColor = Theme.AccentHover;
            _lnkDetails.VisitedLinkColor = Theme.Accent;
            _lnkDetails.LinkBehavior = LinkBehavior.HoverUnderline;
            _lnkDetails.AutoSize = true;
            _lnkDetails.Location = new Point(0, 162);
            _lnkDetails.BackColor = Color.White;
            _lnkDetails.LinkClicked += delegate { SetDetailsExpanded(!_logExpanded); };
            page.Controls.Add(_lnkDetails);

            _progressHint = new NoticeBar();
            _progressHint.Tone = NoticeTone.Info;
            _progressHint.Message = "安装程序正在写入程序文件与快捷方式，请勿关闭此窗口。";
            _progressHint.Location = new Point(0, 194);
            _progressHint.Size = new Size(ContentWidth, 40);
            _progressHint.AccessibleName = "安装提示";
            page.Controls.Add(_progressHint);

            _logCard = new CardPanel();
            _logCard.Location = new Point(0, 194);
            _logCard.Size = new Size(ContentWidth, 252);
            _logCard.Visible = false;
            page.Controls.Add(_logCard);

            AddText(_logCard, "安装日志", Theme.UiFont(9F, FontStyle.Bold), Theme.Text, 18, 12, 520);
            _txtLog = new TextBox();
            _txtLog.Location = new Point(18, 36);
            _txtLog.Size = new Size(ContentWidth - 36, 198);
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.BackColor = Color.White;
            _txtLog.ForeColor = Theme.Secondary;
            _txtLog.Font = Theme.UiFont(9F);
            _logCard.Controls.Add(_txtLog);

            AddFixed(page, "日志文件：" + _log.FilePath, Theme.UiFont(8.5F), Theme.Tertiary,
                0, 458, ContentWidth, 16, ContentAlignment.MiddleLeft, true);
        }

        private void BuildFinishPage()
        {
            Panel page = CreatePage();

            SuccessMark mark = new SuccessMark();
            mark.Location = new Point((ContentWidth - mark.Width) / 2, 0);
            mark.Size = new Size(64, 64);
            page.Controls.Add(mark);

            AddFixed(page, "安装完成", Theme.UiFont(24F, FontStyle.Bold), Theme.Text,
                0, 80, ContentWidth, 34, ContentAlignment.MiddleCenter, false);
            AddFixed(page, "TPMT 已成功安装到本机。", Theme.UiFont(10.5F), Theme.Secondary,
                0, 120, ContentWidth, 20, ContentAlignment.MiddleCenter, false);

            CardPanel card = new CardPanel();
            card.Location = new Point((ContentWidth - 516) / 2, 158);
            card.Size = new Size(516, 150);
            page.Controls.Add(card);

            AddText(card, "安装位置", Theme.UiFont(9F), Theme.Secondary, 20, 14, 476);
            _lblFinishPath = AddFixed(card, AppInfo.DefaultInstallDir, Theme.UiFont(9.5F, FontStyle.Bold),
                Theme.Text, 20, 32, 476, 18, ContentAlignment.MiddleLeft, true);

            AddText(card, "常驻代理服务", Theme.UiFont(9F), Theme.Secondary, 20, 64, 476);
            _lblFinishService = AddFixed(card, "安装完成后显示状态", Theme.UiFont(9.5F, FontStyle.Bold),
                Theme.Text, 20, 82, 476, 18, ContentAlignment.MiddleLeft, true);

            _lblFinishVersion = AddText(card, "版本 " + AppInfo.Version + " · MIT License",
                Theme.UiFont(8.5F), Theme.Tertiary, 20, 118, 476);

            CardPanel launchCard = new CardPanel();
            launchCard.Location = new Point((ContentWidth - 516) / 2, 324);
            launchCard.Size = new Size(516, 56);
            page.Controls.Add(launchCard);

            AddText(launchCard, "立即启动 TPMT", Theme.UiFont(10.5F, FontStyle.Bold), Theme.Text, 20, 18, 400);

            _chkFinishLaunch = new ToggleSwitch();
            _chkFinishLaunch.Checked = true;
            _chkFinishLaunch.Location = new Point(launchCard.Width - 20 - _chkFinishLaunch.Width, 14);
            _chkFinishLaunch.AccessibleName = "立即启动 TPMT";
            launchCard.Controls.Add(_chkFinishLaunch);

            _lblFinishWarnings = AddFixed(page, "", Theme.UiFont(9F), Theme.Warning,
                0, 388, ContentWidth, 26, ContentAlignment.MiddleCenter, true);
            _lblFinishWarnings.Visible = false;

            AddFixed(page, "你可以稍后在「设置 → 应用」或开始菜单中卸载 TPMT。",
                Theme.UiFont(9F), Theme.Tertiary, 0, 418, ContentWidth, 18, ContentAlignment.MiddleCenter, false);

            AddLink(page, "查看项目主页与使用文档", 0, 442, ContentWidth, true);
        }

        #endregion

        #region navigation

        private void Go(int step)
        {
            _step = step;
            for (int i = 0; i < _pages.Count; i++)
            {
                _pages[i].Visible = i == step;
                if (i == step) _pages[i].BringToFront();
            }
            _sidebar.StepIndex = step;
            UpdateButtons();

            if (step == 0) _btnNext.Focus();
            else if (step == 1) _chkLicense.Focus();
            else if (step == 2) _txtPath.FocusInput();
            else if (step == 3) _btnBack.Focus();
            else if (step == 4) _btnNext.Focus();
        }

        private void UpdateButtons()
        {
            _btnNext.Kind = ButtonKind.Primary;
            _btnNext.Visible = true;
            _btnNext.Enabled = true;
            _btnBack.Visible = false;
            _btnBack.Enabled = true;

            if (_step == 0)
            {
                _btnNext.Text = "继续";
            }
            else if (_step == 1)
            {
                _btnNext.Text = "继续";
                _btnBack.Visible = true;
                _btnBack.Text = "返回";
            }
            else if (_step == 2)
            {
                _btnNext.Text = "安装";
                _btnBack.Visible = true;
                _btnBack.Text = "返回";
            }
            else if (_step == 3)
            {
                if (_failed)
                {
                    _btnNext.Text = "重试";
                    _btnBack.Visible = true;
                    _btnBack.Text = "关闭";
                }
                else
                {
                    _btnNext.Visible = false;
                    _btnBack.Visible = true;
                    _btnBack.Text = _cancelRequested ? "正在取消…" : "取消安装";
                    _btnBack.Enabled = !_cancelRequested;
                }
            }
            else
            {
                _btnNext.Text = "完成";
            }

            AcceptButton = _btnNext.Visible && _btnNext.Enabled ? _btnNext : null;
        }

        private void OnBack()
        {
            if (_step == 1) Go(0);
            else if (_step == 2) Go(1);
            else if (_step == 3)
            {
                if (_failed)
                {
                    _allowClose = true;
                    Close();
                }
                else
                {
                    OnCancelInstall();
                }
            }
        }

        private void OnNext()
        {
            if (_installing) return;

            if (_step == 0)
            {
                Go(1);
            }
            else if (_step == 1)
            {
                if (_chkLicense != null && !_chkLicense.Checked)
                {
                    MessageBox.Show(this, "请先阅读并同意 MIT 许可证条款。", AppInfo.ProductName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _chkLicense.Focus();
                    return;
                }
                Go(2);
            }
            else if (_step == 2)
            {
                StartInstall();
            }
            else if (_step == 3 && _failed)
            {
                StartInstall();
            }
            else if (_step == 4)
            {
                FinishAndClose();
            }
        }

        private void OnCancelInstall()
        {
            if (!_installing) return;
            if (MessageBox.Show(this, "确定要取消安装吗？已释放的文件将被清理。", AppInfo.ProductName,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            _cancelRequested = true;
            if (_lblStage != null) _lblStage.Text = "正在取消…";
            UpdateButtons();
        }

        private void FinishAndClose()
        {
            _launchAfter = _succeeded && _chkFinishLaunch != null && _chkFinishLaunch.Checked;
            _allowClose = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        #endregion

        #region install

        private void StartInstall()
        {
            string error;
            string dir = FsUtil.ValidateTarget(_txtPath.Text, out error);
            if (dir == null)
            {
                MessageBox.Show(this, error, AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _txtPath.Text = dir;

            try
            {
                if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0 &&
                    !File.Exists(Path.Combine(dir, AppInfo.MainExe)))
                {
                    if (MessageBox.Show(this, "目标目录不是空的，安装程序将继续向其中写入文件。是否继续？",
                            AppInfo.ProductName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    {
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法访问安装目录：" + ex.Message, AppInfo.ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Process[] running = Process.GetProcessesByName("TPMT");
            if (running.Length > 0)
            {
                foreach (Process process in running) process.Dispose();
                if (MessageBox.Show(this, "TPMT 正在运行，安装程序需要先关闭它。是否继续？", AppInfo.ProductName,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    return;
                }
            }

            try
            {
                _removePartialOnCancel = !Directory.Exists(dir);
            }
            catch
            {
                _removePartialOnCancel = false;
            }

            _options.InstallDir = dir;
            _options.DesktopShortcut = _chkDesktop.Checked;
            _options.InstallService = _chkService.Checked;
            _options.LaunchAfter = _chkLaunch.Checked;

            _installing = true;
            _cancelRequested = false;
            _failed = false;
            _succeeded = false;
            _allowClose = false;
            _txtLog.Clear();
            _progress.Value = 0;
            _lblPercent.Text = "0%";
            _lblStage.Text = "准备中…";
            _lblStage.ForeColor = Theme.Secondary;
            SetDetailsExpanded(false);
            Go(3);
            AppendLog("开始安装 " + AppInfo.ProductName + " " + AppInfo.Version);
            AppendLog("目标目录：" + dir);

            Thread thread = new Thread(RunInstall);
            thread.IsBackground = true;
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private void RunInstall()
        {
            try
            {
                InstallResult result = InstallEngine.Install(_options, _log, OnProgress,
                    delegate { return _cancelRequested; });

                Ui(delegate
                {
                    _installing = false;
                    _succeeded = true;
                    _progress.Value = 100;
                    _lblPercent.Text = "100%";
                    _lblStage.Text = "安装完成";
                    _lblStage.ForeColor = Theme.Secondary;
                    AppendLog("安装完成，共 " + result.Files + " 个文件。");
                    foreach (string warning in result.Warnings) AppendLog("警告：" + warning);
                    PopulateFinish(result);
                    Go(4);
                });
            }
            catch (OperationCanceledException)
            {
                _log.Write("用户取消了安装。");
                Ui(delegate
                {
                    _installing = false;
                    _cancelRequested = false;
                    _allowClose = true;
                    AppendLog("安装已取消。");
                    try
                    {
                        if (_removePartialOnCancel && Directory.Exists(_options.InstallDir))
                        {
                            Directory.Delete(_options.InstallDir, true);
                        }
                    }
                    catch
                    {
                    }
                    MessageBox.Show(this, "安装已取消。", AppInfo.ProductName, MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    DialogResult = DialogResult.Cancel;
                    Close();
                });
            }
            catch (Exception ex)
            {
                _log.Write("安装失败：" + ex);
                Ui(delegate
                {
                    _installing = false;
                    _failed = true;
                    _lblStage.Text = "安装失败";
                    _lblStage.ForeColor = Theme.Danger;
                    AppendLog("错误：" + ex.Message);
                    SetDetailsExpanded(true);
                    UpdateButtons();
                    MessageBox.Show(this, "安装失败：\r\n" + ex.Message + "\r\n\r\n日志：\r\n" + _log.FilePath,
                        AppInfo.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                });
            }
        }

        private void OnProgress(int percent, string message)
        {
            Ui(delegate
            {
                _progress.Value = percent;
                _lblPercent.Text = percent + "%";
                _lblStage.Text = message;
                AppendLog(message);
            });
        }

        private void PopulateFinish(InstallResult result)
        {
            _lblFinishPath.Text = result.InstallDir;
            bool serviceInstalled = ServiceHelper.Exists();
            _lblFinishService.Text = serviceInstalled ? "已安装并运行" : "未安装（可稍后在设置中安装）";
            _lblFinishVersion.Text = "版本 " + AppInfo.Version + " · MIT License";

            if (result.Warnings.Count > 0)
            {
                _lblFinishWarnings.Text = "注意：" + result.Warnings[0] +
                                          (result.Warnings.Count > 1
                                              ? "（另有 " + (result.Warnings.Count - 1) + " 条警告）"
                                              : "");
                _lblFinishWarnings.Visible = true;
            }
            else
            {
                _lblFinishWarnings.Visible = false;
            }

            _chkFinishLaunch.Checked = _options.LaunchAfter;
        }

        private void SetDetailsExpanded(bool expanded)
        {
            _logExpanded = expanded;
            if (_logCard != null) _logCard.Visible = expanded;
            if (_progressHint != null) _progressHint.Visible = !expanded;
            if (_lnkDetails != null)
            {
                _lnkDetails.Text = expanded ? "\u25BE 隐藏详细信息" : "\u25B8 显示详细信息";
                _lnkDetails.LinkArea = new LinkArea(0, _lnkDetails.Text.Length);
            }
        }

        private void AppendLog(string message)
        {
            if (_txtLog == null) return;
            _txtLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + "\r\n");
            _txtLog.SelectionStart = _txtLog.TextLength;
            _txtLog.ScrollToCaret();
        }

        private void Ui(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(action);
            else action();
        }

        #endregion

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (_installing)
                {
                    MessageBox.Show(this, "安装正在进行。请等待完成，或点击「取消安装」。", AppInfo.ProductName,
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    Close();
                }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void SavePreview(string directory)
        {
            Directory.CreateDirectory(directory);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Show();
            Application.DoEvents();

            for (int i = 0; i < _pages.Count; i++)
            {
                Go(i);
                Application.DoEvents();
                Refresh();
                using (Bitmap bitmap = new Bitmap(Width, Height))
                {
                    DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                    bitmap.Save(Path.Combine(directory, "step-" + i + ".png"), ImageFormat.Png);
                }

                if (i == 3)
                {
                    SetDetailsExpanded(true);
                    Application.DoEvents();
                    Refresh();
                    using (Bitmap bitmap = new Bitmap(Width, Height))
                    {
                        DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
                        bitmap.Save(Path.Combine(directory, "step-3-details.png"), ImageFormat.Png);
                    }
                    SetDetailsExpanded(false);
                }
            }

            Hide();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_installing)
            {
                e.Cancel = true;
                MessageBox.Show(this, "安装正在进行，请等待完成或点击「取消安装」。", AppInfo.ProductName,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!_succeeded && !_allowClose)
            {
                if (MessageBox.Show(this, "确定要退出安装程序吗？", AppInfo.ProductName,
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }

            if (_succeeded && _chkFinishLaunch != null) _launchAfter = _chkFinishLaunch.Checked;

            base.OnFormClosing(e);

            if (_launchAfter && !string.IsNullOrEmpty(_options.InstallDir))
            {
                try
                {
                    string exe = Path.Combine(_options.InstallDir, AppInfo.MainExe);
                    if (File.Exists(exe))
                    {
                        Process.Start(new ProcessStartInfo(exe)
                        {
                            WorkingDirectory = _options.InstallDir,
                            UseShellExecute = true
                        });
                    }
                }
                catch (Exception ex)
                {
                    _log.Write("启动 TPMT 失败：" + ex.Message);
                }
            }
        }
    }
}
