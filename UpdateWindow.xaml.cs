using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using U_Wii_X_Fusion.Core.Update;

namespace U_Wii_X_Fusion
{
    public partial class UpdateWindow : Window
    {
        private readonly UpdateService _updateService;
        private ReleaseInfo _latestRelease;
        private string _currentVersion;

        /// <summary>用户在下载过程中点了「取消」并关闭了窗口</summary>
        private volatile bool _cancelled;

        public UpdateWindow(UpdateService updateService, string currentVersion)
        {
            InitializeComponent();
            var icon = App.GetWindowIcon();
            if (icon != null) Icon = icon;
            _updateService = updateService;
            _currentVersion = currentVersion;
            Loaded += UpdateWindow_Loaded;
        }

        private async void UpdateWindow_Loaded(object sender, RoutedEventArgs e)
        {
            txtCurrentVersion.Text = $"当前版本: {_currentVersion}";
            await CheckForUpdatesAsync();
        }

        private async Task CheckForUpdatesAsync()
        {
            try
            {
                _latestRelease = await _updateService.GetLatestReleaseAsync();
                txtLatestVersion.Text = $"最新版本: {_latestRelease.Version}";
                
                if (_updateService.IsNewerVersion(_latestRelease.Version, _currentVersion))
                {
                    txtStatus.Text = $"发现新版本 {_latestRelease.Version}！";
                    txtStatus.Foreground = System.Windows.Media.Brushes.Green;
                    btnDownload.IsEnabled = true;
                    
                    if (!string.IsNullOrEmpty(_latestRelease.Body))
                    {
                        txtReleaseNotes.Text = "更新内容：\n" + _latestRelease.Body;
                        txtReleaseNotes.Visibility = Visibility.Visible;
                    }
                }
                else
                {
                    txtStatus.Text = "当前已是最新版本。";
                    txtStatus.Foreground = System.Windows.Media.Brushes.Gray;
                    btnDownload.IsEnabled = false;
                }
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"检查更新失败: {ex.Message}";
                txtStatus.Foreground = System.Windows.Media.Brushes.Red;
                btnDownload.IsEnabled = false;
            }
        }

        private async void BtnDownload_Click(object sender, RoutedEventArgs e)
        {
            if (_latestRelease == null || string.IsNullOrEmpty(_latestRelease.DownloadUrl))
            {
                MessageBox.Show("无法获取下载地址。", "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            btnDownload.IsEnabled = false;
            btnCancel.IsEnabled = false;
            pbDownload.Visibility = Visibility.Visible;
            pbDownload.Value = 0;
            txtStatus.Text = "正在下载更新包...";
            txtStatus.Foreground = System.Windows.Media.Brushes.Black;

            try
            {
                var progress = new Progress<int>(p => pbDownload.Value = p);
                string zipPath = await _updateService.DownloadUpdateAsync(_latestRelease.DownloadUrl, progress);

                txtStatus.Text = "正在解压更新包...";
                pbDownload.Value = 0;
                string extractDir = _updateService.ExtractUpdate(zipPath);

                txtStatus.Text = "正在准备安装...";
                string targetDir = AppDomain.CurrentDomain.BaseDirectory;
                string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                int pid = Process.GetCurrentProcess().Id;

                _updateService.CreateUpdateScript(extractDir, targetDir, exePath, pid);

                MessageBox.Show("更新文件已下载并准备就绪。程序将在关闭后自动更新并重启。\n请点击【关闭】按钮完成更新。",
                    "更新准备完成", MessageBoxButton.OK, MessageBoxImage.Information);

                // 关键：下载是 await 的，期间用户可能已点「取消」关掉本窗口，
                // 甚至主窗口已隐藏到托盘 / 正打开着数据库查询窗口。
                // 此时若直接 Shutdown，会把主窗口一并关掉，导致
                // RestoreMainWindowFromTray() 对已关闭的窗口调用 Show() 而抛异常。
                if (_cancelled || !IsVisible)
                {
                    MessageBox.Show("更新包已下载并准备就绪，请手动重启程序以完成更新。",
                        "更新就绪", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                string hint = "\n\n您可关闭本窗口后再次点击「下载并更新」重试，或从 GitHub Releases 页面手动下载 ZIP 并解压覆盖。";
                MessageBox.Show("下载或应用更新失败：" + ex.Message + hint, "更新失败", MessageBoxButton.OK, MessageBoxImage.Error);
                txtStatus.Text = "更新失败，可重试或手动下载。";
                txtStatus.Foreground = System.Windows.Media.Brushes.Red;
                btnDownload.IsEnabled = true;
                btnCancel.IsEnabled = true;
                pbDownload.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            _cancelled = true;
            Close();
        }
    }
}
