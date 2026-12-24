using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using U_Wii_X_Fusion.Core.Settings;
using U_Wii_X_Fusion.Core.Update;

namespace U_Wii_X_Fusion
{
    /// <summary>
    /// App.xaml 的交互逻辑
    /// </summary>
    public partial class App : Application
    {
        /// <summary>主题名称到 XAML 文件路径的映射</summary>
        private static readonly System.Collections.Generic.Dictionary<string, string> ThemeMap =
            new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "Default", "Themes/DefaultTheme.xaml" },
                { "Blue", "Themes/BlueTheme.xaml" },
                { "Green", "Themes/GreenTheme.xaml" },
                { "Purple", "Themes/PurpleTheme.xaml" },
                { "Orange", "Themes/OrangeTheme.xaml" },
                { "Cyan", "Themes/CyanTheme.xaml" }
            };

        /// <summary>当前主题名称</summary>
        public static string CurrentTheme { get; private set; } = "Default";

        public App()
        {
            // 全局兜底：没有这些处理器时，UI 线程上任何未捕获异常都会让进程直接消失（闪退）
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += TaskScheduler_UnobservedTaskException;
        }

        private void App_DispatcherUnhandledException(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            LogException("DispatcherUnhandledException", e.Exception);
            try
            {
                MessageBox.Show(
                    "程序遇到一个未处理的错误，已记录到日志：\n" + GetLogPath() + "\n\n" + e.Exception.Message,
                    "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            catch { }
            e.Handled = true; // 不让进程直接退出
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            LogException("AppDomain.UnhandledException", e.ExceptionObject as Exception);
        }

        private void TaskScheduler_UnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            LogException("UnobservedTaskException", e.Exception);
            e.SetObserved();
        }

        /// <summary>崩溃日志路径：%LOCALAPPDATA%\U-Wii-X Fusion\logs\crash-yyyyMMdd.log</summary>
        public static string GetLogPath()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "U-Wii-X Fusion", "logs");
            return Path.Combine(dir, "crash-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
        }

        private static void LogException(string source, Exception ex)
        {
            try
            {
                string path = GetLogPath();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string text = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}{Environment.NewLine}{ex}{Environment.NewLine}{new string('-', 80)}{Environment.NewLine}";
                File.AppendAllText(path, text);
            }
            catch { }
        }

        /// <summary>切换主题（运行时动态替换资源字典）</summary>
        public static void SwitchTheme(string themeName)
        {
            if (!ThemeMap.ContainsKey(themeName))
                themeName = "Default";

            var source = new Uri(ThemeMap[themeName], UriKind.Relative);

            // 移除旧的主题字典
            var oldDict = Current.Resources.MergedDictionaries.Count > 0
                ? Current.Resources.MergedDictionaries[0]
                : null;
            if (oldDict != null)
                Current.Resources.MergedDictionaries.Remove(oldDict);

            // 添加新的主题字典（必须在索引0，以便样式中的 StaticResource 能正确解析）
            var newDict = new ResourceDictionary { Source = source };
            Current.Resources.MergedDictionaries.Insert(0, newDict);

            CurrentTheme = themeName;
        }

        /// <summary>从程序目录 icons 下加载窗口图标（优先 icon.ico，其次 icon.png），供主窗口和子窗口使用。</summary>
        public static System.Windows.Media.ImageSource GetWindowIcon()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string iconPath = Path.Combine(baseDir, "icons", "icon.ico");
                if (!File.Exists(iconPath))
                    iconPath = Path.Combine(baseDir, "icons", "icon.png");
                if (File.Exists(iconPath))
                    return BitmapFrame.Create(new Uri(iconPath, UriKind.Absolute));
            }
            catch { }
            return null;
        }

        // Fit the initial window in the actual monitor work area (WPF units, not raw pixels).
        internal static void FitWindowOnOpen(Window window)
        {
            RoutedEventHandler fit = null;
            fit = (sender, args) =>
            {
                window.Loaded -= fit;
                var source = System.Windows.PresentationSource.FromVisual(window);
                if (source?.CompositionTarget == null) return;
                var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(window).Handle);
                var area = screen.WorkingArea;
                var work = new System.Windows.Media.MatrixTransform(source.CompositionTarget.TransformFromDevice).TransformBounds(
                    new Rect(area.X, area.Y, area.Width, area.Height));
                FitWindowToArea(window, work);
            };
            window.Loaded += fit;
        }

        internal static void FitWindowToArea(Window window, Rect work)
        {
            if (window.WindowState != WindowState.Normal || work.Width <= 0 || work.Height <= 0) return;
            // Leave a little clearance for the resize border and taskbar.
            work.Inflate(-Math.Min(10, work.Width / 10), -Math.Min(10, work.Height / 10));
            window.MinWidth = Math.Min(window.MinWidth, work.Width);
            window.MinHeight = Math.Min(window.MinHeight, work.Height);
            window.Width = Math.Min(window.ActualWidth > 0 ? window.ActualWidth : window.Width, work.Width);
            window.Height = Math.Min(window.ActualHeight > 0 ? window.ActualHeight : window.Height, work.Height);
            window.Left = Math.Max(work.Left, Math.Min(window.Left, work.Right - window.Width));
            window.Top = Math.Max(work.Top, Math.Min(window.Top, work.Bottom - window.Height));
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            
            // 如果启用了自动更新，在后台检查更新（不阻塞启动）
            var settings = SettingsManager.GetSettings();
            if (settings.AutoUpdate)
            {
                Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(3000); // 延迟3秒，让主窗口先显示

                        // 限流保护：启动时不要频繁打 GitHub API
                        try
                        {
                            var s = SettingsManager.GetSettings();
                            if (s.LastUpdateCheckUtc.HasValue)
                            {
                                var age = DateTime.UtcNow - s.LastUpdateCheckUtc.Value;
                                if (age < TimeSpan.FromHours(6))
                                    return;
                            }
                        }
                        catch { /* ignore */ }

                        var updateService = new UpdateService("wei134102", "U-Wii-X-Fusion");
                        string currentVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0.0";
                        var latest = await updateService.GetLatestReleaseAsync();
                        
                        if (updateService.IsNewerVersion(latest.Version, currentVersion))
                        {
                            // 在UI线程显示更新窗口
                            Dispatcher.Invoke(() =>
                            {
                                // 用户正在操作时不要打断：
                                // 主窗口已隐藏到托盘（例如正开着数据库查询窗口）时弹模态更新窗，
                                // 关闭主窗口会连带关闭子窗口，导致恢复主窗口时抛异常。
                                var main = MainWindow;
                                if (main == null || !main.IsVisible)
                                    return;

                                bool hasModalChild = Current.Windows
                                    .OfType<Window>()
                                    .Any(w => w != main && w.IsVisible && w.Owner != null);
                                if (hasModalChild)
                                    return;

                                var updateWindow = new UpdateWindow(updateService, currentVersion);
                                updateWindow.ShowDialog();
                            });
                        }
                    }
                    catch
                    {
                        // 静默失败，不影响程序启动
                    }
                });
            }
        }
    }
}
