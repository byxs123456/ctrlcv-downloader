using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Banzi
{
    internal sealed class BoardForm : Form
    {
        internal const string AppTitle = "12142224";

        private static readonly string SettingsDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Banzi");
        private static readonly string SettingsFile = Path.Combine(SettingsDir, "settings.txt");

        private readonly PictureBox previewBox;
        private readonly Label folderLabel;
        private readonly Label statusLabel;
        private readonly Button pasteButton;
        private readonly Button recopyButton;
        private readonly Button downloadButton;
        private readonly Button saveAsButton;
        private readonly Button chooseFolderButton;
        private readonly Button autoOpenButton;
        private readonly Button exitButton;
        private readonly Button uninstallButton;
        private readonly ToolTip toolTip;

        private Bitmap currentImage;
        private string defaultFolder;
        private bool autoOpenFolder;

        public BoardForm()
        {
            LoadSettings();

            Text = AppTitle;
            BackColor = Color.White;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(520, 632);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            toolTip = new ToolTip();

            folderLabel = new Label();
            folderLabel.AutoEllipsis = true;
            folderLabel.BackColor = Color.White;
            folderLabel.Location = new Point(12, 10);
            folderLabel.Size = new Size(496, 24);
            folderLabel.TextAlign = ContentAlignment.MiddleLeft;
            folderLabel.Font = new Font(Font.FontFamily, 8.5f);
            Controls.Add(folderLabel);

            previewBox = new PictureBox();
            previewBox.BackColor = Color.White;
            previewBox.BorderStyle = BorderStyle.FixedSingle;
            previewBox.Location = new Point(12, 40);
            previewBox.Size = new Size(496, 360);
            previewBox.SizeMode = PictureBoxSizeMode.Zoom;
            previewBox.TabStop = false;
            Controls.Add(previewBox);

            pasteButton = MakeButton("粘贴", 12, 412);
            recopyButton = MakeButton("再复制", 268, 412);
            downloadButton = MakeButton("下载到默认文件夹", 12, 458);
            saveAsButton = MakeButton("另存为", 268, 458);
            chooseFolderButton = MakeButton("选择默认文件夹", 12, 504);
            autoOpenButton = MakeButton("下载后是否自动打开文件夹：关", 268, 504);
            exitButton = MakeButton("退出", 12, 550);
            uninstallButton = MakeButton("卸载", 268, 550);

            pasteButton.Click += delegate { PasteFromClipboard(true); };
            recopyButton.Click += delegate { RecopyToClipboard(); };
            downloadButton.Click += delegate { DownloadToDefaultFolder(); };
            saveAsButton.Click += delegate { SaveAs(); };
            chooseFolderButton.Click += delegate { ChooseDefaultFolder(); };
            autoOpenButton.Click += delegate { ToggleAutoOpen(); };
            exitButton.Click += delegate { Close(); };
            uninstallButton.Click += delegate { Uninstall(); };

            statusLabel = new Label();
            statusLabel.AutoEllipsis = true;
            statusLabel.BackColor = Color.White;
            statusLabel.Location = new Point(12, 598);
            statusLabel.Size = new Size(496, 22);
            statusLabel.Text = "就绪";
            Controls.Add(statusLabel);

            UpdateFolderLabel();
            UpdateAutoOpenText();
            UpdateUiState();
        }

        private Button MakeButton(string text, int x, int y)
        {
            Button button = new Button();
            button.Text = text;
            button.Location = new Point(x, y);
            button.Size = new Size(240, 38);
            button.BackColor = Color.White;
            button.ForeColor = Color.Black;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderColor = Color.FromArgb(200, 200, 200);
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(245, 245, 245);
            button.FlatAppearance.MouseDownBackColor = Color.FromArgb(230, 230, 230);
            button.UseVisualStyleBackColor = false;
            button.Cursor = Cursors.Hand;
            Controls.Add(button);
            return button;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Opening the app reads the clipboard once for convenience.
            // It never saves anything by itself and never changes the clipboard.
            PasteFromClipboard(true);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (previewBox != null) previewBox.Image = null;
            if (currentImage != null)
            {
                currentImage.Dispose();
                currentImage = null;
            }
            if (toolTip != null) toolTip.Dispose();
            base.OnFormClosed(e);
        }

        private void UpdateUiState()
        {
            bool hasImage = currentImage != null;
            recopyButton.Enabled = hasImage;
            downloadButton.Enabled = hasImage;
            saveAsButton.Enabled = hasImage;
            UpdateFolderLabel();
            UpdateAutoOpenText();
        }

        private void UpdateFolderLabel()
        {
            folderLabel.Text = "默认文件夹：" + defaultFolder;
            toolTip.SetToolTip(folderLabel, defaultFolder);
        }

        private void UpdateAutoOpenText()
        {
            autoOpenButton.Text = "下载后是否自动打开文件夹：" + (autoOpenFolder ? "开" : "关");
        }

        private void SetImage(Bitmap bitmap)
        {
            Bitmap old = currentImage;
            currentImage = bitmap;
            previewBox.Image = bitmap;
            if (old != null) old.Dispose();
            UpdateUiState();
        }

        private void PasteFromClipboard(bool announceNoImage)
        {
            Bitmap bitmap = null;
            try
            {
                bitmap = ReadClipboardImage();
            }
            catch (Exception ex)
            {
                statusLabel.Text = "读取剪贴板失败：" + ex.Message;
                return;
            }

            if (bitmap == null)
            {
                if (announceNoImage)
                    statusLabel.Text = "剪贴板里没有图片。先截图或复制图片，再点“粘贴”。";
                return;
            }

            SetImage(bitmap);
            statusLabel.Text = string.Format("已读取剪贴板图片：{0} × {1}", bitmap.Width, bitmap.Height);
        }

        private Bitmap ReadClipboardImage()
        {
            Exception last = null;

            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    IDataObject data = Clipboard.GetDataObject();
                    if (data == null) return null;

                    // Prefer the PNG format when the source app offers it, so alpha is kept.
                    try
                    {
                        if (data.GetDataPresent("PNG"))
                        {
                            object raw = data.GetData("PNG");
                            byte[] bytes = raw as byte[];
                            Stream stream = raw as Stream;

                            if ((bytes == null || bytes.Length == 0) && stream != null)
                            {
                                if (stream.CanSeek) stream.Position = 0;
                                using (MemoryStream buffer = new MemoryStream())
                                {
                                    stream.CopyTo(buffer);
                                    bytes = buffer.ToArray();
                                }
                            }

                            if (bytes != null && bytes.Length > 0)
                            {
                                using (MemoryStream pngStream = new MemoryStream(bytes))
                                using (Image image = Image.FromStream(pngStream))
                                {
                                    return new Bitmap(image);
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Malformed PNG data: fall through to the bitmap format.
                    }

                    if (Clipboard.ContainsImage())
                    {
                        using (Image image = Clipboard.GetImage())
                        {
                            if (image != null) return new Bitmap(image);
                        }
                    }

                    return null;
                }
                catch (Exception ex)
                {
                    last = ex;
                    Thread.Sleep(80);
                }
            }

            if (last != null) throw last;
            return null;
        }

        private bool TrySetClipboardImage(Image image)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    Clipboard.SetImage(image);
                    return true;
                }
                catch
                {
                    Thread.Sleep(80);
                }
            }
            return false;
        }

        private void RecopyToClipboard()
        {
            if (currentImage == null) return;

            if (TrySetClipboardImage(currentImage))
                statusLabel.Text = "已把当前图片复制到剪贴板。";
            else
                statusLabel.Text = "复制失败：剪贴板正被其他程序占用，请再试一次。";
        }

        private void DownloadToDefaultFolder()
        {
            if (currentImage == null) return;

            try
            {
                if (!Directory.Exists(defaultFolder)) Directory.CreateDirectory(defaultFolder);

                string baseName = BuildBaseName();
                string path = UniquePngPath(defaultFolder, baseName);
                currentImage.Save(path, ImageFormat.Png);

                if (autoOpenFolder) OpenContainingFolder(path);
                statusLabel.Text = "已下载：" + path;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "下载失败：" + ex.Message, AppTitle,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SaveAs()
        {
            if (currentImage == null) return;

            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "另存为";
                dialog.Filter = "PNG 图片|*.png";
                dialog.DefaultExt = "png";
                dialog.AddExtension = true;
                dialog.OverwritePrompt = true;
                dialog.FileName = BuildBaseName() + ".png";
                if (Directory.Exists(defaultFolder)) dialog.InitialDirectory = defaultFolder;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                string path = dialog.FileName;
                if (!path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) path += ".png";

                try
                {
                    currentImage.Save(path, ImageFormat.Png);
                    statusLabel.Text = "已另存为：" + path;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "保存失败：" + ex.Message, AppTitle,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ChooseDefaultFolder()
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "选择保存图片的默认文件夹";
                dialog.ShowNewFolderButton = true;

                string start = defaultFolder;
                if (!Directory.Exists(start))
                    start = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                dialog.SelectedPath = start;

                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (string.IsNullOrWhiteSpace(dialog.SelectedPath)) return;

                defaultFolder = dialog.SelectedPath;
                SaveSettings();
                UpdateFolderLabel();
                statusLabel.Text = "默认文件夹已改为：" + defaultFolder;
            }
        }

        private void ToggleAutoOpen()
        {
            autoOpenFolder = !autoOpenFolder;
            SaveSettings();
            UpdateAutoOpenText();
            statusLabel.Text = autoOpenFolder
                ? "下载后会自动打开文件夹。"
                : "下载后不会自动打开文件夹。";
        }

        private void Uninstall()
        {
            DialogResult result = MessageBox.Show(this,
                "卸载会删除 板子.exe 和设置文件，已下载的图片不会删除。\r\n" +
                "任务栏上固定的图标需要你自己取消固定。\r\n\r\n确定卸载吗？",
                AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (result != DialogResult.Yes) return;

            try
            {
                string installerUninstaller = FindInstallerUninstaller();
                if (installerUninstaller != null)
                    LaunchUninstallHelper(installerUninstaller);
                else
                    LaunchUninstallHelper();
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "卸载失败：" + ex.Message, AppTitle,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string FindInstallerUninstaller()
        {
            try
            {
                string[] files = Directory.GetFiles(Application.StartupPath, "unins*.exe");
                return files.Length > 0 ? files[0] : null;
            }
            catch
            {
                return null;
            }
        }

        private void LaunchUninstallHelper(string installerUninstaller = null)
        {
            int processId;
            using (Process process = Process.GetCurrentProcess())
            {
                processId = process.Id;
            }

            string exePath = Application.ExecutablePath;
            string tempScript = Path.Combine(Path.GetTempPath(),
                "banzi_uninstall_" + Guid.NewGuid().ToString("N") + ".ps1");

            StringBuilder script = new StringBuilder();
            script.AppendLine("$ErrorActionPreference = 'SilentlyContinue'");
            script.AppendLine("for ($i = 0; $i -lt 100; $i++) {");
            script.AppendLine("    if (-not (Get-Process -Id " + processId + " -ErrorAction SilentlyContinue)) { break }");
            script.AppendLine("    Start-Sleep -Milliseconds 200");
            script.AppendLine("}");
            script.AppendLine("Start-Sleep -Milliseconds 300");
            if (installerUninstaller != null)
            {
                script.AppendLine("Start-Process -FilePath '" + EscapePowerShellLiteral(installerUninstaller) + "' -ArgumentList '/SILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait");
            }
            else
            {
                script.AppendLine("Remove-Item -LiteralPath '" + EscapePowerShellLiteral(exePath) + "' -Force");
                script.AppendLine("Remove-Item -LiteralPath '" + EscapePowerShellLiteral(SettingsDir) + "' -Recurse -Force");
            }
            script.AppendLine("Remove-Item -LiteralPath $PSCommandPath -Force");

            File.WriteAllText(tempScript, script.ToString(), new UTF8Encoding(true));

            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = "powershell.exe";
            info.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + tempScript + "\"";
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.WindowStyle = ProcessWindowStyle.Hidden;
            Process.Start(info);
        }

        private static string EscapePowerShellLiteral(string value)
        {
            return value.Replace("'", "''");
        }

        private string BuildBaseName()
        {
            return "板子_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }

        private static string UniquePngPath(string folder, string baseName)
        {
            string path = Path.Combine(folder, baseName + ".png");
            int index = 2;
            while (File.Exists(path))
            {
                path = Path.Combine(folder, baseName + "_" + index + ".png");
                index++;
            }
            return path;
        }

        private static void OpenContainingFolder(string filePath)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = "explorer.exe";
                info.Arguments = "/select,\"" + filePath + "\"";
                info.UseShellExecute = true;
                Process.Start(info);
            }
            catch
            {
                // The file is already saved; failing to open Explorer is harmless.
            }
        }

        private void LoadSettings()
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrWhiteSpace(pictures))
                pictures = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrWhiteSpace(pictures))
                pictures = Environment.CurrentDirectory;

            defaultFolder = Path.Combine(pictures, "板子");
            autoOpenFolder = false;

            try
            {
                if (File.Exists(SettingsFile))
                {
                    string[] lines = File.ReadAllLines(SettingsFile, Encoding.UTF8);
                    foreach (string line in lines)
                    {
                        if (line.StartsWith("Folder=", StringComparison.Ordinal))
                        {
                            string folder = line.Substring("Folder=".Length).Trim();
                            if (folder.Length > 0) defaultFolder = folder;
                        }
                        else if (line.StartsWith("AutoOpen=", StringComparison.Ordinal))
                        {
                            autoOpenFolder = line.Substring("AutoOpen=".Length).Trim() == "1";
                        }
                    }
                }
            }
            catch
            {
                // Broken or unreadable settings: fall back to the defaults.
            }
        }

        private void SaveSettings()
        {
            try
            {
                Directory.CreateDirectory(SettingsDir);
                string content = "Folder=" + defaultFolder + Environment.NewLine +
                                 "AutoOpen=" + (autoOpenFolder ? "1" : "0");
                File.WriteAllText(SettingsFile, content, new UTF8Encoding(false));
            }
            catch
            {
                // Saving settings is best effort; the app keeps working.
            }
        }
    }

    internal static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\Banzi_12142224", out createdNew))
            {
                if (!createdNew)
                {
                    IntPtr hwnd = FindWindow(null, BoardForm.AppTitle);
                    if (hwnd != IntPtr.Zero)
                    {
                        ShowWindow(hwnd, 9); // SW_RESTORE
                        SetForegroundWindow(hwnd);
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new BoardForm());
            }
        }
    }
}
