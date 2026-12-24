using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using U_Wii_X_Fusion.Core;
using U_Wii_X_Fusion.Core.GameIdentification;
using U_Wii_X_Fusion.Core.Models;
using U_Wii_X_Fusion.Core.Settings;
using U_Wii_X_Fusion.Core.Update;
using U_Wii_X_Fusion.Database.Local;

namespace U_Wii_X_Fusion
{
    /// <summary>用于目标分区下拉框的项</summary>
    public sealed class DriveItem
    {
        public string DisplayName { get; set; }
        public string RootPath { get; set; }
    }

    /// <summary>
    /// MainWindow.xaml 的交互逻辑
    /// </summary>
    public partial class MainWindow : Window
    {
        private WiiGameDatabase _wiiDatabase;
        // 三种来源各自的游戏列表
        private readonly List<GameInfo> _directoryGames = new List<GameInfo>();
        private readonly List<GameInfo> _disk1Games = new List<GameInfo>();
        private readonly List<GameInfo> _disk2Games = new List<GameInfo>();
        private List<GameInfo> _scannedGames;  // 当前正在显示/操作的 Wii/NGC 游戏列表（引用上述三者之一）
        private string _coverPath;
        private string _wiiuCoverPath;
        private string _xboxCoverPath;
        private string _disc1CoverPath;
        private string _disc2CoverPath;
        private readonly WiiGameIdentifier _wiiIdentifier = new WiiGameIdentifier();
        private readonly NgcGameIdentifier _ngcIdentifier = new NgcGameIdentifier();
        private enum GameListSource { Directory, Disk1, Disk2 }
        private GameListSource _currentListSource = GameListSource.Directory;
        private string _disk1Root;
        private string _disk2Root;

        // Wii U：数据库与游戏列表
        private WiiUGameDatabase _wiiuDatabase;
        private WiiUGamesJsonLookup _wiiuGamesJsonLookup;
        private WiiUTitlesJsonLookup _wiiuTitlesJsonLookup;
        private readonly List<GameInfo> _wiiuGames = new List<GameInfo>();
        private readonly WiiUGameIdentifier _wiiuIdentifier = new WiiUGameIdentifier();
        private readonly HashSet<string> _wiiuImportedListIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly string[] BuiltinWiiGenres =
        {
            "Action", "Adventure", "Arcade", "Education", "Family", "Fighting",
            "Music", "Party", "Platformer", "Puzzle", "Racing", "RPG",
            "Shooter", "Simulation", "Sports", "Strategy", "WiiWare"
        };
        private static readonly string[] BuiltinWiiControllers =
        {
            "Wii Remote", "Nunchuk", "Classic Controller", "Classic Controller Pro",
            "GameCube Controller", "Wii Zapper", "Balance Board", "Wii Wheel",
            "MotionPlus", "Guitar", "Drums", "Microphone"
        };
        private static readonly string[] BuiltinWiiUGenres =
        {
            "Action", "Adventure", "Arcade", "Education", "Family", "Fighting",
            "Music", "Party", "Platformer", "Puzzle", "Racing", "RPG",
            "Shooter", "Simulation", "Sports", "Strategy"
        };
        private static readonly string[] BuiltinWiiUControllers =
        {
            "Wii U GamePad", "Wii U Pro Controller", "Wii Remote", "Nunchuk",
            "Classic Controller", "GameCube Controller", "Balance Board", "Touch", "Motion"
        };

        private readonly List<GameInfo> _xboxGames = new List<GameInfo>();
        private Xbox360TitlesDatabase _xboxTitlesDatabase;
        private readonly Xbox360GameIdentifier _xboxIdentifier = new Xbox360GameIdentifier();

        private System.Windows.Forms.NotifyIcon _notifyIcon;
        private WiiPluginEditorWindow _wiiPluginEditorWindow;

        public MainWindow()
        {
            InitializeComponent();
            App.FitWindowOnOpen(this);
            LoadWindowIcon();
            InitializeHeader();
            // 默认显示目录来源的游戏列表
            _scannedGames = _directoryGames;
            dgGames.ItemsSource = _scannedGames;
            InitializeDatabase();
            InitializeWiiUDatabase();
            if (dgGamesWiiU != null)
                dgGamesWiiU.ItemsSource = _wiiuGames;
            InitializeXboxDatabase();
            if (dgGamesXbox != null)
                dgGamesXbox.ItemsSource = _xboxGames;
            SetupEventHandlers();
            Closed += MainWindow_Closed;
            LoadSettings();
            ApplyLanguage();
            LoadCoverPath();
            LoadWiiUCoverPath();
            LoadXboxCoverPath();
            LoadDisc1CoverPath();
            LoadDisc2CoverPath();
            LoadDrives();
            UpdateSourceSelection();
            RefreshWiiFilterOptions();
            ApplyWiiFilters();
            RefreshWiiUFilterOptions();
            ApplyWiiUFilters();
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            UpdateGameCount(); // 初始化时显示 0
            UpdateWiiListStatus();
            UpdateWiiUGameCount();
            UpdateWiiUListStatus();
            UpdateXboxGameCount();
            UpdateXboxListStatus();
            var statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            statusTimer.Tick += (s, _) =>
            {
                if (_scanInProgress) return;
                UpdateWiiListStatus();
                UpdateWiiUListStatus();
                UpdateXboxListStatus();
            };
            statusTimer.Start();
            Closed += (s, _) => statusTimer.Stop();

            StateChanged += (s, _) => UpdateMaximizeIcon();
        }

        private void InitializeXboxDatabase()
        {
            try
            {
                _xboxTitlesDatabase = new Xbox360TitlesDatabase();
                _xboxTitlesDatabase.Initialize();
            }
            catch { }
        }

        private void LoadWindowIcon()
        {
            var icon = App.GetWindowIcon();
            if (icon != null) Icon = icon;
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            _mainWindowClosed = true;
            _wiiFilterTimer?.Stop();
            _wiiuFilterTimer?.Stop();
            _xboxFilterTimer?.Stop();
            _notifyIcon?.Dispose();
            _notifyIcon = null;
        }

        /// <summary>主窗口是否已进入关闭流程：关闭后 WPF 不允许再 Show()</summary>
        private bool _mainWindowClosed;

        /// <summary>隐藏主窗口到任务栏右下角（系统托盘）</summary>
        private void ShowMainWindowToTray(string tooltipText)
        {
            if (_mainWindowClosed)
                return;

            if (_notifyIcon == null)
            {
                _notifyIcon = new System.Windows.Forms.NotifyIcon();
                string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icons", "icon.ico");
                if (File.Exists(iconPath))
                {
                    try { _notifyIcon.Icon = new System.Drawing.Icon(iconPath); }
                    catch { }
                }
                _notifyIcon.DoubleClick += (s, _) => { RestoreMainWindowFromTray(); };
            }
            _notifyIcon.Text = tooltipText;
            _notifyIcon.Visible = true;
            Hide();
        }

        /// <summary>从托盘恢复并显示主窗口</summary>
        private void RestoreMainWindowFromTray()
        {
            if (_notifyIcon != null)
                _notifyIcon.Visible = false;

            // 主窗口已被关闭时不能再 Show()（会抛 InvalidOperationException）。
            // 典型场景：查询窗口打开期间主窗口被关掉（如更新完成后 Application.Shutdown()、
            // 用户从任务栏关闭），子窗口被连带关闭、ShowDialog 返回，随后走到这里。
            if (_mainWindowClosed)
                return;

            try
            {
                if (!IsVisible)
                    Show();
                if (WindowState == WindowState.Minimized)
                    WindowState = WindowState.Normal;
                Activate();
            }
            catch (InvalidOperationException)
            {
                _mainWindowClosed = true;
            }
        }

        private void InitializeHeader()
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0.0";
            if (txtHeaderVersion != null)
                txtHeaderVersion.Text = $"v{version}";

            Title = $"U-Wii-X Fusion v{version}";
        }

        // ==================================================================
        //  自绘标题栏（无边框窗口）
        // ==================================================================

        private const int WM_GETMINMAXINFO = 0x0024;
        private const int MONITOR_DEFAULTTONEAREST = 0x00000002;

        private const string IconMaximizePath = "M 0.5,0.5 H 9.5 V 9.5 H 0.5 Z";
        private const string IconRestorePath =
            "M 0.5,2.5 H 7.5 V 9.5 H 0.5 Z M 2.5,2.5 V 0.5 H 9.5 V 7.5 H 7.5";

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MinMaxInfo
        {
            public NativePoint ptReserved;
            public NativePoint ptMaxSize;
            public NativePoint ptMaxPosition;
            public NativePoint ptMinTrackSize;
            public NativePoint ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int cbSize;
            public NativeRect rcMonitor;
            public NativeRect rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, int dwFlags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            var hwnd = new WindowInteropHelper(this).Handle;
            var source = HwndSource.FromHwnd(hwnd);
            if (source != null)
                source.AddHook(WndProc);

            UpdateMaximizeIcon();
        }

        /// <summary>
        /// 无边框窗口（WindowStyle=None + WindowChrome）最大化时会按"工作区 + 边框"计算尺寸，
        /// 导致窗口溢出屏幕、任务栏被盖住。这里按当前显示器工作区强制修正。
        /// </summary>
        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WM_GETMINMAXINFO)
                return IntPtr.Zero;

            try
            {
                var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (monitor != IntPtr.Zero)
                {
                    var info = new MonitorInfo();
                    info.cbSize = Marshal.SizeOf(typeof(MonitorInfo));
                    if (GetMonitorInfo(monitor, ref info))
                    {
                        var mmi = (MinMaxInfo)Marshal.PtrToStructure(lParam, typeof(MinMaxInfo));
                        mmi.ptMaxPosition.X = info.rcWork.Left - info.rcMonitor.Left;
                        mmi.ptMaxPosition.Y = info.rcWork.Top - info.rcMonitor.Top;
                        mmi.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left;
                        mmi.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top;
                        Marshal.StructureToPtr(mmi, lParam, true);
                    }
                }
            }
            catch
            {
                // 修正失败时交回系统默认处理，不让窗口因此崩溃
            }

            return IntPtr.Zero;
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }

        private void UpdateMaximizeIcon()
        {
            if (icoMaximize == null)
                return;

            bool maximized = WindowState == WindowState.Maximized;
            try
            {
                icoMaximize.Data = Geometry.Parse(maximized ? IconRestorePath : IconMaximizePath);
            }
            catch
            {
                // 图标绘制失败不影响窗口功能
            }

            if (btnMaximize != null)
                btnMaximize.ToolTip = maximized ? "向下还原" : "最大化";
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            ToggleMaximize();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void InitializeDatabase()
        {
            try
            {
                _wiiDatabase = new WiiGameDatabase();
                _wiiDatabase.Initialize();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"初始化数据库时出错: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void InitializeWiiUDatabase()
        {
            try
            {
                var dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");
                _wiiuDatabase = new WiiUGameDatabase(
                    Path.Combine(dataDir, "wiiutdb.xml"),
                    Path.Combine(dataDir, "gametitle_wiiu.txt"));
                _wiiuDatabase.Initialize();
                _wiiuTitlesJsonLookup = new WiiUTitlesJsonLookup(Path.Combine(dataDir, "wiiu_titles.json"));
                _wiiuTitlesJsonLookup.Initialize();
                _wiiuGamesJsonLookup = new WiiUGamesJsonLookup(Path.Combine(dataDir, "wiiu_games.json"));
                _wiiuGamesJsonLookup.Initialize();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Wii U database init: {ex.Message}");
            }
        }

        private void SetupEventHandlers()
        {
            btnSaveSettings.Click += BtnSaveSettings_Click;
            btnBrowseCoverPath.Click += BtnBrowseCoverPath_Click;
            if (btnBrowseWiiUCoverPath != null)
                btnBrowseWiiUCoverPath.Click += BtnBrowseWiiUCoverPath_Click;
            if (btnBrowseXboxCoverPath != null)
                btnBrowseXboxCoverPath.Click += BtnBrowseXboxCoverPath_Click;
            if (btnBrowseDisc1CoverPath != null)
                btnBrowseDisc1CoverPath.Click += BtnBrowseDisc1CoverPath_Click;
            if (btnBrowseDisc2CoverPath != null)
                btnBrowseDisc2CoverPath.Click += BtnBrowseDisc2CoverPath_Click;
            btnBrowseGamePath.Click += BtnBrowseGamePath_Click;
            btnBrowseDatabasePath.Click += BtnBrowseDatabasePath_Click;
            btnCheckUpdate.Click += BtnCheckUpdate_Click;
            // 模拟器路径浏览按钮
            if (btnBrowseDolphin != null) btnBrowseDolphin.Click += BtnBrowseDolphin_Click;
            if (btnBrowseSwitch != null) btnBrowseSwitch.Click += BtnBrowseSwitch_Click;
            if (btnBrowsePlayStation != null) btnBrowsePlayStation.Click += BtnBrowsePlayStation_Click;
            // btnWiiPluginEditor 已在 XAML 中指定 Click="BtnWiiPluginEditor_Click"，此处不再重复订阅，否则会弹出两个窗口
        }

        private void BtnEmulationWii_Click(object sender, RoutedEventArgs e)
        {
            var manager = new EmulationWiiManagerWindow { Owner = this };
            manager.ShowDialog();
        }

        private void BtnWiiPluginEditor_Click(object sender, RoutedEventArgs e)
        {
            Hide();
            _wiiPluginEditorWindow = new WiiPluginEditorWindow();
            _wiiPluginEditorWindow.Closed += (s, _) =>
            {
                Show();
                WindowState = WindowState.Normal;
                Activate();
                _wiiPluginEditorWindow = null;
            };
            _wiiPluginEditorWindow.Show();
        }

        private static string GetComboDisplayValue(ComboBox comboBox)
        {
            if (comboBox?.SelectedItem is ComboBoxItem item)
                return item.Content?.ToString();
            return comboBox?.SelectedItem?.ToString();
        }

        private static string NormalizeGameId(string gameId)
        {
            return string.IsNullOrWhiteSpace(gameId) ? string.Empty : gameId.Trim().ToUpperInvariant();
        }

        private void RefreshWiiFilterOptions()
        {
            if (cmbWiiGenreFilter == null || cmbWiiControllerFilter == null || cmbWiiPlayersFilter == null || _scannedGames == null)
                return;

            _refreshingFilterOptions = true;
            try
            {
                string selectedGenre = GetComboDisplayValue(cmbWiiGenreFilter) ?? "全部类别";
                string selectedController = GetComboDisplayValue(cmbWiiControllerFilter) ?? "全部控制器";
                string selectedPlayers = GetComboDisplayValue(cmbWiiPlayersFilter) ?? "全部人数";

                // 先放入“全部”选项，保证下拉框永不为空
                cmbWiiGenreFilter.Items.Clear();
                cmbWiiGenreFilter.Items.Add(new ComboBoxItem { Content = "全部类别" });
                cmbWiiControllerFilter.Items.Clear();
                cmbWiiControllerFilter.Items.Add(new ComboBoxItem { Content = "全部控制器" });
                cmbWiiPlayersFilter.Items.Clear();
                cmbWiiPlayersFilter.Items.Add(new ComboBoxItem { Content = "全部人数" });

                try
                {
                    var genres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    var controllers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    // 固定内置词库：保证程序启动后即可筛选
                    foreach (var genre in BuiltinWiiGenres)
                        genres.Add(genre);
                    foreach (var controller in BuiltinWiiControllers)
                        controllers.Add(controller);

                    foreach (var game in _scannedGames.Where(g => g != null))
                    {
                        // 1) 优先使用列表中已补全字段
                        if (game.Genres != null)
                        {
                            foreach (var genre in game.Genres.Where(s => !string.IsNullOrWhiteSpace(s)))
                                genres.Add(genre.Trim());
                        }
                        if (game.Controllers != null)
                        {
                            foreach (var controller in game.Controllers.Where(s => !string.IsNullOrWhiteSpace(s)))
                                controllers.Add(controller.Trim());
                        }

                        // 2) 兜底：按游戏ID回查数据库，解决“列表里未补全导致下拉为空”
                        if ((genres.Count == 0 || controllers.Count == 0) && _wiiDatabase != null)
                        {
                            string gameId = NormalizeGameId(game.GameId);
                            if (!string.IsNullOrEmpty(gameId))
                            {
                                var dbGame = _wiiDatabase.GetGame(gameId);
                                if (dbGame != null)
                                {
                                    if (dbGame.Genres != null)
                                    {
                                        foreach (var genre in dbGame.Genres.Where(s => !string.IsNullOrWhiteSpace(s)))
                                            genres.Add(genre.Trim());
                                    }
                                    if (dbGame.Controllers != null)
                                    {
                                        foreach (var controller in dbGame.Controllers.Where(s => !string.IsNullOrWhiteSpace(s)))
                                            controllers.Add(controller.Trim());
                                    }
                                }
                            }
                        }
                    }

                    foreach (var genre in genres.OrderBy(s => s))
                        cmbWiiGenreFilter.Items.Add(new ComboBoxItem { Content = genre });
                    foreach (var controller in controllers.OrderBy(s => s))
                        cmbWiiControllerFilter.Items.Add(new ComboBoxItem { Content = controller });

                    foreach (var p in Enumerable.Range(1, 8))
                        cmbWiiPlayersFilter.Items.Add(new ComboBoxItem { Content = $"{p}人" });

                    foreach (var p in _scannedGames.Where(g => g != null && g.Players > 0).Select(g => g.Players).Distinct().OrderBy(v => v))
                    {
                        string text = $"{p}人";
                        bool exists = cmbWiiPlayersFilter.Items.OfType<ComboBoxItem>()
                            .Any(i => string.Equals(i.Content?.ToString(), text, StringComparison.OrdinalIgnoreCase));
                        if (!exists) cmbWiiPlayersFilter.Items.Add(new ComboBoxItem { Content = text });
                    }
                }
                catch
                {
                    // 保持“全部”可用，不阻断页面
                }

                SelectComboByValue(cmbWiiGenreFilter, selectedGenre, "全部类别");
                SelectComboByValue(cmbWiiControllerFilter, selectedController, "全部控制器");
                SelectComboByValue(cmbWiiPlayersFilter, selectedPlayers, "全部人数");
            }
            finally { _refreshingFilterOptions = false; }
        }

        private static void SelectComboByValue(ComboBox comboBox, string preferredValue, string fallbackValue)
        {
            string target = string.IsNullOrWhiteSpace(preferredValue) ? fallbackValue : preferredValue;
            foreach (var item in comboBox.Items.OfType<ComboBoxItem>())
            {
                if (string.Equals(item.Content?.ToString(), target, StringComparison.OrdinalIgnoreCase))
                {
                    comboBox.SelectedItem = item;
                    return;
                }
            }
            comboBox.SelectedIndex = 0;
        }

        private Func<GameInfo, bool> CreateWiiFilter()
        {
            string genre = GetComboDisplayValue(cmbWiiGenreFilter);
            string controller = GetComboDisplayValue(cmbWiiControllerFilter);
            string playersText = GetComboDisplayValue(cmbWiiPlayersFilter);
            string searchText = txtWiiSearch?.Text?.Trim() ?? string.Empty;

            bool genreAll = string.IsNullOrWhiteSpace(genre) || genre == "全部类别";
            bool controllerAll = string.IsNullOrWhiteSpace(controller) || controller == "全部控制器";
            bool playersAll = string.IsNullOrWhiteSpace(playersText) || playersText == "全部人数";
            bool searchAll = string.IsNullOrWhiteSpace(searchText);
            if (genreAll && controllerAll && playersAll && searchAll) return game => true;

            int? players = null;
            if (!playersAll && playersText.EndsWith("人"))
            {
                string num = playersText.TrimEnd('人').Trim();
                if (int.TryParse(num, out int p) && p > 0)
                    players = p;
            }

            return game =>
            {
                bool genreMatch = genreAll || (game?.Genres != null && game.Genres.Any(g => string.Equals(g, genre, StringComparison.OrdinalIgnoreCase)));
                bool controllerMatch = controllerAll || (game?.Controllers != null && game.Controllers.Any(c => string.Equals(c, controller, StringComparison.OrdinalIgnoreCase)));
                bool playersMatch = playersAll || (game != null && game.Players == players);

                bool searchMatch = searchAll ||
                    (!string.IsNullOrWhiteSpace(game?.GameId) && game.GameId.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(game?.Title) && game.Title.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(game?.ChineseTitle) && game.ChineseTitle.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0);

                return genreMatch && controllerMatch && playersMatch && searchMatch;
            };
        }

        private void ApplyWiiFilters()
        {
            if (_refreshingFilterOptions) return;
            _wiiFilterTimer?.Stop();
            if (dgGames == null || _scannedGames == null) return;
            var view = CollectionViewSource.GetDefaultView(dgGames.ItemsSource ?? _scannedGames);
            if (view == null) return;
            var matches = CreateWiiFilter();
            view.Filter = obj => matches(obj as GameInfo);
            UpdateGameCount();
        }

        private void CmbWiiFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyWiiFilters();
        }

        private void BtnWiiFilterReset_Click(object sender, RoutedEventArgs e)
        {
            SelectComboByValue(cmbWiiGenreFilter, "全部类别", "全部类别");
            SelectComboByValue(cmbWiiControllerFilter, "全部控制器", "全部控制器");
            SelectComboByValue(cmbWiiPlayersFilter, "全部人数", "全部人数");
            if (txtWiiSearch != null) txtWiiSearch.Text = string.Empty;
            ApplyWiiFilters();
        }

        private void BtnWiiSearch_Click(object sender, RoutedEventArgs e)
        {
            ApplyWiiFilters();
        }

        private void BtnWiiClearSearch_Click(object sender, RoutedEventArgs e)
        {
            if (txtWiiSearch != null) txtWiiSearch.Text = string.Empty;
            ApplyWiiFilters();
        }

        private void TxtWiiSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            ScheduleFilter(ref _wiiFilterTimer, ApplyWiiFilters);
        }

        private void BtnWiiFilterToggle_Click(object sender, RoutedEventArgs e)
        {
            var content = pnlWiiFilterContent;
            var arrow = arrowWiiFilter;
            
            if (content.Visibility == Visibility.Collapsed)
            {
                content.Visibility = Visibility.Visible;
                arrow.Data = Geometry.Parse("M 4 0 L 0 4 L 8 4 Z");
            }
            else
            {
                content.Visibility = Visibility.Collapsed;
                arrow.Data = Geometry.Parse("M 0 4 L 4 8 L 8 4 Z");
            }
        }

        private void BtnCheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            var updateService = new UpdateService("wei134102", "U-Wii-X-Fusion");
            string currentVersion = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0.0";
            var updateWindow = new UpdateWindow(updateService, currentVersion) { Owner = this };
            updateWindow.ShowDialog();
        }

        /// <summary>加载可用的磁盘分区（移动硬盘、U盘、其他分区）供选择</summary>
        private void LoadDrives()
        {
            var drives = new List<DriveItem>();
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (!drive.IsReady) continue;
                    try
                    {
                        string label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? "本地磁盘" : drive.VolumeLabel;
                        string sizeStr = "未知大小";
                        if (drive.TotalSize > 0)
                        {
                            double gb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
                            sizeStr = $"{gb:F1} GB";
                        }
                        string typeStr = drive.DriveType == DriveType.Removable ? "可移动" :
                                         drive.DriveType == DriveType.Fixed ? "本地" : drive.DriveType.ToString();
                        drives.Add(new DriveItem
                        {
                            DisplayName = $"{drive.Name} {label} ({sizeStr}) [{typeStr}]",
                            RootPath = drive.RootDirectory.FullName
                        });
                    }
                    catch { /* 忽略无权限的盘 */ }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("无法枚举驱动器: " + ex.Message);
            }
            if (cboDiskDrive != null)
            {
                cboDiskDrive.ItemsSource = drives;
                // 不自动选中盘符，避免默认选到 C 盘导致误扫描
                cboDiskDrive.SelectedIndex = -1;
                if (txtDiskDrivePlaceholder != null)
                {
                    txtDiskDrivePlaceholder.Visibility = Visibility.Visible;
                }
            }
        }

        private async void CboDiskDrive_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var di = cboDiskDrive.SelectedItem as DriveItem;
            if (txtDiskDrivePlaceholder != null)
            {
                txtDiskDrivePlaceholder.Visibility = di == null ? Visibility.Visible : Visibility.Collapsed;
            }
            if (di == null || _scanInProgress) return;
            if (_currentListSource == GameListSource.Disk1)
            {
                _disk1Root = di.RootPath;
                // 选中盘符后立即扫描该磁盘的 wbfs/games 目录
                await ScanGamesFromDiskRoot(_disk1Root);
            }
            else if (_currentListSource == GameListSource.Disk2)
            {
                _disk2Root = di.RootPath;
                await ScanGamesFromDiskRoot(_disk2Root);
            }
        }

        /// <summary>更新游戏数量统计显示</summary>
        private void UpdateGameCount()
        {
            if (txtGameCount == null || _scannedGames == null) return;
            var visibleGames = dgGames != null ? dgGames.Items.OfType<GameInfo>() : _scannedGames;
            int wiiCount = visibleGames.Count(g => g.Platform == "Wii");
            int ngcCount = visibleGames.Count(g => IsNgcGame(g));
            txtGameCount.Text = $"Wii: {wiiCount}  |  NGC: {ngcCount}";
        }

        private static bool IsNgcGame(GameInfo g)
        {
            if (g == null) return false;
            // 兼容数据库/识别器可能写成 "NGC" 或 "GameCube"
            return string.Equals(g.Platform, "NGC", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(g.PlatformType, "NGC", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(g.Platform, "GameCube", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(g.PlatformType, "GameCube", StringComparison.OrdinalIgnoreCase);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "0 B";
            string[] u = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            double n = bytes;
            while (n >= 1024 && i < u.Length - 1) { n /= 1024; i++; }
            return $"{n:F2} {u[i]}";
        }

        private void UpdateWiiListStatus()
        {
            int selCount = _scannedGames.Count(g => g.IsSelected);
            long selSize = _scannedGames.Where(g => g.IsSelected).Sum(g => g.Size);
            string driveInfo = "";
            try
            {
                string rootPath = null;
                if (_currentListSource == GameListSource.Disk1)
                    rootPath = _disk1Root;
                else if (_currentListSource == GameListSource.Disk2)
                    rootPath = _disk2Root;

                if (!string.IsNullOrWhiteSpace(rootPath))
                {
                    string root = Path.GetPathRoot(rootPath);
                    if (!string.IsNullOrEmpty(root))
                    {
                        var d = new DriveInfo(root);
                        if (d.IsReady)
                            driveInfo = $"  目标磁盘({root.TrimEnd('\\')}): 剩余 {FormatSize(d.TotalFreeSpace)} | 总 {FormatSize(d.TotalSize)}";
                    }
                }
            }
            catch
            {
                driveInfo = "";
            }

            txtWiiListStatus.Text = $"选中: {selCount} 个，共 {FormatSize(selSize)}{driveInfo}";
        }

        #region Wii 扫描与拷贝

        private bool _scanInProgress;
        private DispatcherTimer _wiiFilterTimer, _wiiuFilterTimer, _xboxFilterTimer;
        private bool _refreshingFilterOptions;

        private static void ScheduleFilter(ref DispatcherTimer timer, Action apply)
        {
            if (timer == null)
            {
                var pending = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
                pending.Tick += (sender, args) => { pending.Stop(); apply(); };
                timer = pending;
            }
            timer.Stop();
            timer.Start();
        }


        // The worker owns its staging list; the UI only sees it after success.
        private async Task<List<GameInfo>> RunScanAsync(Func<List<GameInfo>> scan, TextBlock status)
        {
            if (_scanInProgress) return null;
            _scanInProgress = true;
            var previousCursor = Cursor;
            var previousStatus = status?.Text;
            IsEnabled = false;
            Cursor = Cursors.Wait;
            if (status != null) status.Text = AppLanguage.L("正在扫描游戏…", "Scanning games...");
            try { return await Task.Run(scan); }
            catch (Exception ex)
            {
                if (!_mainWindowClosed)
                    MessageBox.Show(AppLanguage.L("扫描失败: ", "Scan failed: ") + ex.Message, "U-Wii-X Fusion", MessageBoxButton.OK, MessageBoxImage.Error);
                return null;
            }
            finally
            {
                _scanInProgress = false;
                if (!_mainWindowClosed)
                {
                    IsEnabled = true;
                    Cursor = previousCursor;
                    if (status != null) status.Text = previousStatus;
                }
            }
        }

        private static void MergeScannedGames(List<GameInfo> target, List<GameInfo> scanned, bool replace)
        {
            if (replace) target.Clear();
            var paths = new HashSet<string>(target.Select(g => g.Path), StringComparer.OrdinalIgnoreCase);
            foreach (var game in scanned)
                if (paths.Add(game.Path)) target.Add(game);
        }

        private async Task ScanWiiPathsAsync(IEnumerable<string> paths, bool replace, List<GameInfo> target)
        {
            var roots = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var scanned = await RunScanAsync(() =>
            {
                var result = new List<GameInfo>();
                foreach (var path in roots)
                {
                    var folderGames = new List<GameInfo>();
                    ScanWiiDirectory(path, folderGames);
                    MergeScannedGames(result, folderGames, false);
                }
                PostProcessNgcMultiDisc(result);
                return result;
            }, txtWiiListStatus);
            if (_mainWindowClosed || scanned == null) return;
            MergeScannedGames(target, scanned, replace);
            if (_scannedGames == target)
            {
                RefreshWiiFilterOptions();
                ApplyWiiFilters();
                UpdateWiiListStatus();
            }
        }

        private void ScanWiiDirectory(string path, List<GameInfo> targetList)
        {
            var imageExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".iso", ".wad", ".gcm" };
            var splitExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".wbfs", ".wbf1", ".wbf2", ".wbf3", ".wbf4" };
            var allFiles = Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories)
                .Where(file => splitExts.Contains(Path.GetExtension(file)) ||
                    imageExts.Contains(Path.GetExtension(file))).ToList();
            // 1) 分组：同一目录下 同主名的 .wbfs/.wbf1~.wbf4 视为一个分割游戏
            var wbfsGroups = new Dictionary<string, List<(string filePath, long size)>>(StringComparer.OrdinalIgnoreCase);
            foreach (string file in allFiles)
            {
                string ext = Path.GetExtension(file);
                if (string.IsNullOrEmpty(ext) || !splitExts.Contains(ext)) continue;
                try
                {
                    string dir = Path.GetDirectoryName(file);
                    string baseName = Path.GetFileNameWithoutExtension(file);
                    string key = dir + "\0" + baseName;
                    if (!wbfsGroups.TryGetValue(key, out var list))
                    {
                        list = new List<(string, long)>();
                        wbfsGroups[key] = list;
                    }
                    long len = new FileInfo(file).Length;
                    list.Add((file, len));
                }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"跳过 {file}: {ex.Message}"); }
            }

            foreach (var kv in wbfsGroups)
            {
                var list = kv.Value;
                string wbfsPath = list.FirstOrDefault(f => f.filePath.EndsWith(".wbfs", StringComparison.OrdinalIgnoreCase)).filePath;
                if (string.IsNullOrEmpty(wbfsPath)) continue; // 必须有 .wbfs 主文件
                long totalSize = list.Sum(f => f.size);
                string baseName = Path.GetFileNameWithoutExtension(wbfsPath);

                // 对 .wbfs 分割游戏，仍然通过 Wii 标识器识别基础信息，然后汇总大小。
                var game = _wiiIdentifier.IdentifyGame(wbfsPath);
                if (game == null) continue;
                game.Size = totalSize;

                // 如果标识器已经从文件内容中解析出了 GameId，则优先使用；
                // 否则回退为文件基名（兼容老的“ID.wbfs / xxx [ID].wbfs”命名）。
                string idForDb = !string.IsNullOrWhiteSpace(game.GameId) ? game.GameId : baseName;
                if (string.IsNullOrWhiteSpace(game.GameId))
                    game.GameId = idForDb;

                EnrichGameFromDatabase(game, idForDb);
                targetList.Add(game);
            }

            // 2) 单文件游戏：仅 .iso / .wad / .gcm（.wbfs 已在上面分组中处理，含单独一个 .wbfs 的情况）
            foreach (string file in allFiles)
            {
                string ext = Path.GetExtension(file);
                if (string.IsNullOrEmpty(ext)) continue;
                if (!ext.Equals(".iso", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".wad", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".gcm", StringComparison.OrdinalIgnoreCase))
                    continue;

                GameInfo game = null;
                if (_wiiIdentifier.IsSupportedFormat(file))
                    game = _wiiIdentifier.IdentifyGame(file);
                else if (_ngcIdentifier.IsSupportedFormat(file))
                    game = _ngcIdentifier.IdentifyGame(file);

                if (game != null)
                {
                    string baseName = Path.GetFileNameWithoutExtension(file);

                    // 若标识器从光盘头中读出了 GameId，则优先用 GameId 去数据库匹配；
                    // 否则仍然回退为文件名基名。
                    string idForDb = !string.IsNullOrWhiteSpace(game.GameId) ? game.GameId : baseName;
                    if (string.IsNullOrWhiteSpace(game.GameId))
                        game.GameId = idForDb;

                    EnrichGameFromDatabase(game, idForDb);
                    targetList.Add(game);
                }
            }
        }

        /// <summary>
        /// 针对 NGC Dolphin 布局，将同一目录下的 game.iso / disc2.iso / sys 视为一个游戏：
        /// - 使用 game.iso 对应的 GameInfo 作为主条目；
        /// - 将 disc2.iso 和 sys 文件夹的大小累加到主条目的 Size；
        /// - 删除 disc2.iso 对应的 GameInfo（不再单独显示为一条游戏）。
        /// 不再依赖 Platform/PlatformType 标记，仅依赖目录结构，避免识别阶段将 ISO 误标为 Wii 导致漏算。
        /// </summary>
        private void PostProcessNgcMultiDisc(List<GameInfo> list)
        {
            if (list == null || list.Count == 0) return;

            // 按目录分组所有有路径的条目
            var dirGroups = list
                .Where(g => !string.IsNullOrEmpty(g.Path))
                .GroupBy(g => Path.GetDirectoryName(g.Path) ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var toRemove = new HashSet<GameInfo>();

            foreach (var group in dirGroups)
            {
                string dir = group.Key;
                if (string.IsNullOrEmpty(dir)) continue;

                // 目录下必须存在 game.iso，才按 NGC Dolphin 游戏处理
                var primary = group.FirstOrDefault(g =>
                    string.Equals(Path.GetFileName(g.Path), "game.iso", StringComparison.OrdinalIgnoreCase));
                if (primary == null) continue;

                long extraSize = 0;

                // disc2.iso 额外镜像：优先通过 GameInfo 找到，其次直接看文件
                foreach (var g in group)
                {
                    if (ReferenceEquals(g, primary)) continue;
                    var fileName = Path.GetFileName(g.Path);
                    if (string.Equals(fileName, "disc2.iso", StringComparison.OrdinalIgnoreCase))
                    {
                        try { extraSize += new FileInfo(g.Path).Length; } catch { }
                        toRemove.Add(g);
                    }
                }

                // 如果没有单独的 GameInfo 记录，也尝试直接按文件夹扫一遍 disc2.iso
                string disc2Path = Path.Combine(dir, "disc2.iso");
                if (File.Exists(disc2Path) && !group.Any(g => string.Equals(g.Path, disc2Path, StringComparison.OrdinalIgnoreCase)))
                {
                    try { extraSize += new FileInfo(disc2Path).Length; } catch { }
                }

                // sys 文件夹大小
                try
                {
                    string sysDir = Path.Combine(dir, "sys");
                    if (Directory.Exists(sysDir))
                    {
                        foreach (var f in Directory.EnumerateFiles(sysDir, "*", SearchOption.AllDirectories))
                        {
                            try { extraSize += new FileInfo(f).Length; }
                            catch { /* ignore individual file errors */ }
                        }
                    }
                }
                catch { /* ignore */ }

                primary.Size += extraSize;
            }

            if (toRemove.Count > 0)
            {
                list.RemoveAll(g => toRemove.Contains(g));
            }
        }

        private void BtnAddSource_Click(object sender, RoutedEventArgs e)
        {
            // 仅在“目录”模式下允许添加文件/目录
            _currentListSource = GameListSource.Directory;
            UpdateSourceSelection();
            _scannedGames = _directoryGames;
            if (dgGames != null)
                dgGames.ItemsSource = _scannedGames;
            if (btnAddSource.ContextMenu != null)
            {
                btnAddSource.ContextMenu.PlacementTarget = btnAddSource;
                btnAddSource.ContextMenu.IsOpen = true;
            }
        }

        private async void MenuAddDirectory_Click(object sender, RoutedEventArgs e)
        {
            _currentListSource = GameListSource.Directory;
            UpdateSourceSelection();
            _scannedGames = _directoryGames;
            if (dgGames != null)
                dgGames.ItemsSource = _scannedGames;
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择包含 Wii/NGC 游戏的目录";
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    await ScanWiiPathsAsync(new[] { dlg.SelectedPath }, false, _directoryGames);
                }
            }
        }

        private async void MenuAddFile_Click(object sender, RoutedEventArgs e)
        {
            _currentListSource = GameListSource.Directory;
            UpdateSourceSelection();
            _scannedGames = _directoryGames;
            if (dgGames != null)
                dgGames.ItemsSource = _scannedGames;
            var ofd = new OpenFileDialog
            {
                Title = "选择 Wii/NGC 游戏文件",
                Filter = "游戏镜像 (*.iso;*.wbfs;*.wad;*.gcm)|*.iso;*.wbfs;*.wad;*.gcm|所有文件 (*.*)|*.*",
                Multiselect = true
            };
            if (ofd.ShowDialog() != true) return;

            var files = ofd.FileNames;
            if (files == null || files.Length == 0) return;

            // 简单复用目录扫描逻辑：对所选文件所在目录进行补充扫描（不清空）
            await ScanWiiPathsAsync(files.Select(Path.GetDirectoryName).Where(Directory.Exists), false, _directoryGames);
        }

        private void EnrichGameFromDatabase(GameInfo game, string baseName)
        {
            var dbGame = _wiiDatabase?.GetGame(baseName);
            if (dbGame == null && baseName.IndexOfAny(new[] { ' ', '[' }) > 0)
            {
                string extractedId = baseName.Split(new[] { ' ', '[' }, 2)[0].Trim();
                dbGame = _wiiDatabase?.GetGame(extractedId);
                if (dbGame != null)
                    game.GameId = extractedId;
            }
            if (dbGame != null)
            {
                // 基础标题信息
                game.Title = dbGame.Title ?? baseName;
                game.ChineseTitle = dbGame.ChineseTitle ?? string.Empty;

                // 平台及类型
                if (!string.IsNullOrWhiteSpace(dbGame.Platform))
                    game.Platform = dbGame.Platform;
                if (!string.IsNullOrWhiteSpace(dbGame.PlatformType))
                    game.PlatformType = dbGame.PlatformType;

                // 详细信息：区域 / 人数 / 厂商
                game.Region = dbGame.Region;
                game.Players = dbGame.Players;
                game.Publisher = dbGame.Publisher;
                game.Developer = dbGame.Developer;

                // 控制器 / 类型 / 语言
                game.Controllers = new List<string>(dbGame.Controllers ?? new List<string>());
                game.Genres = new List<string>(dbGame.Genres ?? new List<string>());
                game.Languages = new List<string>(dbGame.Languages ?? new List<string>());

                // 简介（synopsis）
                game.Synopsis = dbGame.Synopsis;
            }
            else
            {
                game.Title = baseName;
                game.ChineseTitle = string.Empty;
            }
        }

        private void BtnSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (_wiiFilterTimer?.IsEnabled == true) ApplyWiiFilters();
            var matches = CreateWiiFilter();
            if (_scannedGames == null) return;
            // 仅选中当前筛选下的条目，并取消不在筛选内的勾选（与列表视图一致）
            foreach (var g in _scannedGames.Where(x => x != null))
                g.IsSelected = matches(g);
            dgGames.Items.Refresh();
            UpdateWiiListStatus();
        }

        private void BtnInvertSelect_Click(object sender, RoutedEventArgs e)
        {
            if (_wiiFilterTimer?.IsEnabled == true) ApplyWiiFilters();
            var matches = CreateWiiFilter();
            if (_scannedGames == null) return;
            foreach (var g in _scannedGames.Where(x => x != null && matches(x)))
                g.IsSelected = !g.IsSelected;
            dgGames.Items.Refresh();
            UpdateWiiListStatus();
        }

        private void BtnClearSelect_Click(object sender, RoutedEventArgs e)
        {
            if (_scannedGames == null) return;
            foreach (var g in _scannedGames) g.IsSelected = false;
            dgGames.Items.Refresh();
            UpdateWiiListStatus();
        }

        // Wii tab "选择" 菜单项别名
        private void BtnWiiSelectAll_Click(object sender, RoutedEventArgs e) => BtnSelectAll_Click(sender, e);
        private void BtnWiiInvertSelect_Click(object sender, RoutedEventArgs e) => BtnInvertSelect_Click(sender, e);
        private void BtnWiiClearSelect_Click(object sender, RoutedEventArgs e) => BtnClearSelect_Click(sender, e);
        private void BtnWiiSaveList_Click(object sender, RoutedEventArgs e) => BtnSaveList_Click(sender, e);
        private void BtnWiiLoadList_Click(object sender, RoutedEventArgs e) => BtnLoadList_Click(sender, e);

        private void BtnDisc1CoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择磁盘1 封面存储路径（与设置页相同的路径）";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    _disc1CoverPath = folderBrowser.SelectedPath;
                    if (txtDisc1CoverPath != null) txtDisc1CoverPath.Text = _disc1CoverPath;
                }
            }
        }

        private void BtnDisc2CoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择磁盘2 封面存储路径（与设置页相同的路径）";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    _disc2CoverPath = folderBrowser.SelectedPath;
                    if (txtDisc2CoverPath != null) txtDisc2CoverPath.Text = _disc2CoverPath;
                }
            }
        }

        private void BtnWiiCopyLocalCovers_Disk1_Click(object sender, RoutedEventArgs e)
        {
            CopyLocalCoversToDiscFor(_disc1CoverPath, "磁盘1");
        }

        private void BtnWiiCopyLocalCovers_Disk2_Click(object sender, RoutedEventArgs e)
        {
            CopyLocalCoversToDiscFor(_disc2CoverPath, "磁盘2");
        }

        private void BtnWiiCoversMenu_Click(object sender, RoutedEventArgs e)
        {
            if (btnWiiDownloadCovers?.ContextMenu != null)
            {
                btnWiiDownloadCovers.ContextMenu.PlacementTarget = btnWiiDownloadCovers;
                btnWiiDownloadCovers.ContextMenu.IsOpen = true;
            }
        }

        private void BtnWiiDownloadCovers_MenuItemClick(object sender, RoutedEventArgs e)
        {
            DownloadWiiCoversForSelected();
        }

        private async void CopyLocalCoversToDiscFor(string targetCoverPath, string diskName)
        {
            try
            {
                if (string.IsNullOrEmpty(_coverPath) || !Directory.Exists(_coverPath))
                {
                    MessageBox.Show("请先在设置中设置 Wii 封面存储路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (string.IsNullOrWhiteSpace(targetCoverPath))
                {
                    MessageBox.Show($"请先设置{diskName}的封面路径（在设置页或上方按钮设置）。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                string coverBase = _coverPath;
                targetCoverPath = targetCoverPath.Trim();

                // 目标盘必须是就绪的本地驱动器；U 盘/移动硬盘被拔出或休眠时直接拦截，避免 IOException 直接把进程带走
                string targetRoot = Path.GetPathRoot(targetCoverPath);
                if (string.IsNullOrEmpty(targetRoot))
                {
                    MessageBox.Show($"{diskName}的封面路径无效：{targetCoverPath}", "本地封面拷贝", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (targetRoot.Length >= 2 && targetRoot[1] == ':')
                {
                    try
                    {
                        if (!new DriveInfo(targetRoot).IsReady)
                        {
                            MessageBox.Show($"{diskName}（{targetRoot}）未就绪，请确认设备已连接后重试。", "本地封面拷贝", MessageBoxButton.OK, MessageBoxImage.Warning);
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"{diskName}（{targetRoot}）无法访问：{ex.Message}", "本地封面拷贝", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                }

                var selected = _scannedGames == null
                    ? new List<GameInfo>()
                    : _scannedGames.Where(g => g != null && g.IsSelected).ToList();
                if (selected.Count == 0)
                {
                    MessageBox.Show("请先勾选要拷贝封面的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                if (!Directory.Exists(targetCoverPath))
                    Directory.CreateDirectory(targetCoverPath);

                if (txtWiiListStatus != null)
                    txtWiiListStatus.Text = $"  正在拷贝封面到{diskName}（共 {selected.Count} 个游戏）...";

                int copied = 0, skipped = 0, failed = 0;
                var errors = new List<string>();

                await System.Threading.Tasks.Task.Run(() =>
                {
                    string[] coverSubDirs = { "2D", "3d", "disc", "full" };
                    char[] invalidNameChars = Path.GetInvalidFileNameChars();

                    foreach (var game in selected)
                    {
                        if (game == null) continue;
                        string rawId = (game.GameId ?? string.Empty).Trim();
                        if (rawId.Length == 0) continue;

                        // 关键：GameId 可能是从文件名回退来的（含 : ? * | 等），Path.Combine 在 .NET Framework 下会直接抛 ArgumentException
                        if (rawId.IndexOfAny(invalidNameChars) >= 0)
                        {
                            failed++;
                            if (errors.Count < 20) errors.Add($"[非法ID] {rawId}");
                            continue;
                        }

                        string gameId = rawId.ToUpperInvariant();

                        foreach (var subDir in coverSubDirs)
                        {
                            try
                            {
                                string srcFile = Path.Combine(coverBase, subDir, gameId + ".png");
                                if (!File.Exists(srcFile))
                                {
                                    skipped++;
                                    continue;
                                }

                                string dstDir = Path.Combine(targetCoverPath, subDir);
                                Directory.CreateDirectory(dstDir);
                                string dstFile = Path.Combine(dstDir, gameId + ".png");

                                if (TryCopyCoverFile(srcFile, dstFile, out string copyError))
                                {
                                    copied++;
                                }
                                else
                                {
                                    failed++;
                                    if (errors.Count < 20) errors.Add($"{gameId}/{subDir}: {copyError}");
                                }
                            }
                            catch (Exception ex)
                            {
                                failed++;
                                if (errors.Count < 20) errors.Add($"{gameId}/{subDir}: {ex.Message}");
                            }
                        }
                    }
                });

                string msg = $"已拷贝 {copied} 个封面文件到 {diskName}（{targetCoverPath}），跳过 {skipped} 个。";
                if (failed > 0)
                {
                    msg += $"\n失败 {failed} 个（文件被占用 / 只读 / 路径过长 / 磁盘写入失败等）。";
                    if (errors.Count > 0)
                        msg += "\n\n前若干条错误：\n" + string.Join("\n", errors);
                }

                MessageBox.Show(msg, "本地封面拷贝", MessageBoxButton.OK,
                    failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
                UpdateWiiListStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show("拷贝本地封面时出错：" + ex.Message, "本地封面拷贝", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>复制单个封面文件；目标文件被占用或只读时做一次降级重试，失败只返回原因不抛异常。</summary>
        private static bool TryCopyCoverFile(string srcFile, string dstFile, out string error)
        {
            error = null;
            try
            {
                File.Copy(srcFile, dstFile, true);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                // 只读属性导致失败：去掉只读再试一次
                try
                {
                    var attr = File.GetAttributes(dstFile);
                    if ((attr & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
                    {
                        File.SetAttributes(dstFile, attr & ~FileAttributes.ReadOnly);
                        File.Copy(srcFile, dstFile, true);
                        return true;
                    }
                }
                catch (Exception ex2)
                {
                    error = ex2.Message;
                    return false;
                }
                error = "目标文件只读或拒绝访问";
                return false;
            }
            catch (IOException)
            {
                // 目标被其他进程占用时重试一次（杀软/索引器扫描刚写入的文件是常见原因）
                try
                {
                    System.Threading.Thread.Sleep(120);
                    File.Copy(srcFile, dstFile, true);
                    return true;
                }
                catch (Exception ex2)
                {
                    error = ex2.Message;
                    return false;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private void UpdateSourceSelection()
        {
            var buttons = new[] { btnListSourceDirectory, btnListSourceDisk1, btnListSourceDisk2 };
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null) continue;
                if (i == (int)_currentListSource)
                {
                    button.SetResourceReference(Button.BackgroundProperty, "AccentSoft");
                    button.SetResourceReference(Button.BorderBrushProperty, "AccentColor");
                    button.SetResourceReference(Button.ForegroundProperty, "TextPrimary");
                }
                else
                {
                    button.ClearValue(Button.BackgroundProperty);
                    button.ClearValue(Button.BorderBrushProperty);
                    button.ClearValue(Button.ForegroundProperty);
                }
            }
        }

        private void BtnListSourceDirectory_Click(object sender, RoutedEventArgs e)
        {
            _currentListSource = GameListSource.Directory;
            UpdateSourceSelection();
            // 目录模式：显示“添加”按钮，隐藏磁盘下拉框
            if (btnAddSource != null) btnAddSource.Visibility = Visibility.Visible;
            if (cboDiskDrive != null) cboDiskDrive.Visibility = Visibility.Collapsed;

            // 切换到目录来源的列表
            _scannedGames = _directoryGames;
            dgGames.ItemsSource = _scannedGames;
            dgGames.Items.Refresh();
            RefreshWiiFilterOptions();
            ApplyWiiFilters();
            UpdateGameCount();
            UpdateWiiListStatus();
        }

        private void BtnListSourceDisk1_Click(object sender, RoutedEventArgs e)
        {
            _currentListSource = GameListSource.Disk1;
            UpdateSourceSelection();
            // 磁盘模式：隐藏“添加”按钮，显示磁盘下拉框
            if (btnAddSource != null) btnAddSource.Visibility = Visibility.Collapsed;
            if (cboDiskDrive != null)
            {
                cboDiskDrive.Visibility = Visibility.Visible;
                LoadDrives();
                // 不再从配置恢复盘符，用户每次自行选择
                RestoreDiskDriveSelection(GameListSource.Disk1);
            }

            // 切换到磁盘1来源的列表
            _scannedGames = _disk1Games;
            dgGames.ItemsSource = _scannedGames;
            dgGames.Items.Refresh();
            RefreshWiiFilterOptions();
            ApplyWiiFilters();
            UpdateGameCount();
            UpdateWiiListStatus();
        }

        private void BtnListSourceDisk2_Click(object sender, RoutedEventArgs e)
        {
            _currentListSource = GameListSource.Disk2;
            UpdateSourceSelection();
            if (btnAddSource != null) btnAddSource.Visibility = Visibility.Collapsed;
            if (cboDiskDrive != null)
            {
                cboDiskDrive.Visibility = Visibility.Visible;
                LoadDrives();
                RestoreDiskDriveSelection(GameListSource.Disk2);
            }

            // 切换到磁盘2来源的列表
            _scannedGames = _disk2Games;
            dgGames.ItemsSource = _scannedGames;
            dgGames.Items.Refresh();
            RefreshWiiFilterOptions();
            ApplyWiiFilters();
            UpdateGameCount();
            UpdateWiiListStatus();
        }

        private void BtnWiiList_Click(object sender, RoutedEventArgs e)
        {
            if (btnWiiList?.ContextMenu != null)
            {
                btnWiiList.ContextMenu.PlacementTarget = btnWiiList;
                btnWiiList.ContextMenu.IsOpen = true;
            }
        }

        private void MenuWiiListClear_Click(object sender, RoutedEventArgs e)
        {
            if (_scannedGames == null) return;
            _scannedGames.Clear();
            dgGames?.Items.Refresh();
            UpdateGameCount();
            UpdateWiiListStatus();
        }

        private void MenuWiiListRefresh_Click(object sender, RoutedEventArgs e)
        {
            dgGames?.Items.Refresh();
            UpdateGameCount();
            UpdateWiiListStatus();
        }

        private void RestoreDiskDriveSelection(GameListSource source)
        {
            if (cboDiskDrive == null || cboDiskDrive.Items == null) return;

            string root = source == GameListSource.Disk2 ? _disk2Root : _disk1Root;
            if (string.IsNullOrWhiteSpace(root)) return;

            foreach (var item in cboDiskDrive.Items)
            {
                var di = item as DriveItem;
                if (di == null || string.IsNullOrWhiteSpace(di.RootPath)) continue;

                if (string.Equals(di.RootPath, root, StringComparison.OrdinalIgnoreCase) ||
                    root.StartsWith(di.RootPath, StringComparison.OrdinalIgnoreCase))
                {
                    cboDiskDrive.SelectedItem = di;
                    break;
                }
            }
        }

        /// <summary>点击“选择”按钮时，打开悬浮菜单。</summary>
        private void BtnSelectMissingOnDisk_Click(object sender, RoutedEventArgs e)
        {
            if (btnSelectMissingOnDisk?.ContextMenu != null)
            {
                btnSelectMissingOnDisk.ContextMenu.PlacementTarget = btnSelectMissingOnDisk;
                btnSelectMissingOnDisk.ContextMenu.IsOpen = true;
            }
        }

        private void BtnSelectMenu_MouseEnter(object sender, MouseEventArgs e)
        {
            var btn = sender as Button;
            if (btn?.ContextMenu == null) return;
            if (!btn.ContextMenu.IsOpen)
            {
                btn.ContextMenu.PlacementTarget = btn;
                btn.ContextMenu.IsOpen = true;
            }
        }

        private void MenuSelectMissingOnDisk1_Click(object sender, RoutedEventArgs e)
        {
            SelectMissingOnDiskFor(GameListSource.Disk1);
        }

        private void MenuSelectMissingOnDisk2_Click(object sender, RoutedEventArgs e)
        {
            SelectMissingOnDiskFor(GameListSource.Disk2);
        }

        /// <summary>根据指定磁盘（1 或 2），选择该磁盘上不存在的游戏。</summary>
        private void SelectMissingOnDiskFor(GameListSource source)
        {
            if (string.IsNullOrWhiteSpace(_disk1Root) && string.IsNullOrWhiteSpace(_disk2Root))
            {
                MessageBox.Show("请先在上方切换到“磁盘1”或“磁盘2”并选择一个本地磁盘。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string targetRoot = null;
            string diskName = null;
            if (source == GameListSource.Disk1)
            {
                targetRoot = _disk1Root;
                diskName = "磁盘1";
            }
            else if (source == GameListSource.Disk2)
            {
                targetRoot = _disk2Root;
                diskName = "磁盘2";
            }

            if (string.IsNullOrWhiteSpace(targetRoot) || !Directory.Exists(targetRoot))
            {
                MessageBox.Show($"{diskName} 路径未配置或不存在，请先在顶部选择对应磁盘。", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var existingIds = ScanDiskGameIds(targetRoot);
            if (existingIds.Count == 0)
            {
                MessageBox.Show($"{diskName} 下未发现已存在的游戏（根据ID识别）。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            }

            foreach (var g in _scannedGames)
            {
                string id = g.GameId;
                if (string.IsNullOrWhiteSpace(id))
                {
                    g.IsSelected = false;
                    continue;
                }
                g.IsSelected = !existingIds.Contains(id);
            }

            dgGames.Items.Refresh();
            UpdateWiiListStatus();
            MessageBox.Show($"已选择在 {diskName} 上不存在的游戏。", "选择完成", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>扫描指定根目录下已有的游戏ID（根据 wbfs/games 目录中的镜像文件与 GameID 解析）。</summary>
        private HashSet<string> ScanDiskGameIds(string rootPath)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string wiiDir = Path.Combine(rootPath, "wbfs");
                string gcDir = Path.Combine(rootPath, "games");
                var searchRoots = new List<string>();
                if (Directory.Exists(wiiDir)) searchRoots.Add(wiiDir);
                if (Directory.Exists(gcDir)) searchRoots.Add(gcDir);
                if (searchRoots.Count == 0 && Directory.Exists(rootPath))
                    searchRoots.Add(rootPath);

                foreach (var dir in searchRoots)
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
                    {
                        string ext = Path.GetExtension(file).ToLowerInvariant();
                        if (ext != ".wbfs" && ext != ".iso" && ext != ".gcm" && ext != ".wad")
                            continue;

                        string id = null;

                        // 1) 优先从文件名中的 [ID] 或 ID6 提取
                        string name = Path.GetFileNameWithoutExtension(file);
                        int bracketIndex = name.LastIndexOf('[');
                        if (bracketIndex >= 0 && name.EndsWith("]"))
                        {
                            var inside = name.Substring(bracketIndex + 1, name.Length - bracketIndex - 2).Trim();
                            if (inside.Length >= 4)
                                id = inside;
                        }
                        if (string.IsNullOrWhiteSpace(id) && name.Length >= 4 && name.Length <= 8)
                        {
                            // 简单判断：文件名本身就是 ID
                            id = name;
                        }

                        // 2) 读取文件头信息（ISO/GCM/WBFS）
                        if (string.IsNullOrWhiteSpace(id))
                        {
                            if (ext == ".iso" || ext == ".gcm")
                            {
                                if (DiscHeaderReader.TryReadDiscHeader(file, out var hid, out _, out _, out _))
                                    id = hid;
                            }
                            else if (ext == ".wbfs")
                            {
                                if (DiscHeaderReader.TryReadWbfsGameId(file, out var wid))
                                    id = wid;
                            }
                        }

                        if (!string.IsNullOrWhiteSpace(id))
                            ids.Add(id);
                    }
                }
            }
            catch
            {
                // 扫描失败时返回已收集到的（可能为空）
            }

            return ids;
        }

        /// <summary>从指定磁盘根路径扫描 wbfs / games 目录下的 Wii/NGC 游戏，填充当前游戏列表。</summary>
        private async Task ScanGamesFromDiskRoot(string rootPath)
        {
            var target = _currentListSource == GameListSource.Disk2 ? _disk2Games : _disk1Games;
            target.Clear();
            if (_scannedGames == target) dgGames.Items.Refresh();
            var roots = new[] { Path.Combine(rootPath, "wbfs"), Path.Combine(rootPath, "games") };
            var scanned = await RunScanAsync(() =>
            {
                if (!Directory.Exists(rootPath)) throw new DirectoryNotFoundException(rootPath);
                var result = new List<GameInfo>();
                foreach (var path in roots.Where(Directory.Exists)) ScanWiiDirectory(path, result);
                PostProcessNgcMultiDisc(result);
                return result;
            }, txtWiiListStatus);
            if (_mainWindowClosed) return;
            if (scanned != null) MergeScannedGames(target, scanned, true);
            if (_scannedGames == target)
            {
                RefreshWiiFilterOptions();
                ApplyWiiFilters();
                UpdateWiiListStatus();
            }
        }

        /// <summary>
        /// 对选中的游戏进行重命名与整理：
        /// - 目标文件名：GameId.ext（例如：RMCP01.wbfs / RMCP01.iso）
        /// - 目标文件夹名：中文名 + 空格 + [GameId]（如果没有中文名，则使用英文名或 GameId）
        /// - 同一个游戏的分割 WBFS（.wbfs / .wbf1~.wbf4）会一起移动和重命名。
        /// </summary>
        private void BtnRenameGames_Click(object sender, RoutedEventArgs e)
        {
            // 提交 DataGrid 编辑，保证最新勾选状态
            try
            {
                dgGames.CommitEdit(DataGridEditingUnit.Cell, true);
                dgGames.CommitEdit(DataGridEditingUnit.Row, true);
            }
            catch { /* ignore */ }

            var toRename = _scannedGames.Where(g => g.IsSelected).ToList();
            if (toRename.Count == 0)
                toRename = dgGames.SelectedItems.Cast<object>().OfType<GameInfo>().Distinct().ToList();

            if (toRename.Count == 0)
            {
                MessageBox.Show("没有勾选或选中任何游戏。请先勾选复选框或选中行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(
                    $"将对 {toRename.Count} 个游戏执行重命名与整理操作：\n\n" +
                    " - 文件名：GameID.扩展名（例如：RMCP01.wbfs）\n" +
                    " - 文件夹：中文名 + 空格 + [GameID]\n" +
                    " - 支持分割 WBFS（.wbfs/.wbf1/.wbf2/...）一起移动\n\n" +
                    "注意：此操作会在磁盘上移动/重命名实际文件！\n请确认相关游戏未被其他程序占用。",
                    "确认游戏重命名",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            int ok = 0;
            int fail = 0;
            var errors = new List<string>();

            foreach (var game in toRename)
            {
                if (string.IsNullOrWhiteSpace(game.Path) || !File.Exists(game.Path))
                {
                    fail++;
                    errors.Add($"{game.Title ?? game.GameId ?? "(未知游戏)"}: 文件不存在或路径为空。");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(game.GameId))
                {
                    fail++;
                    errors.Add($"{game.Title ?? "(未知游戏)"}: 未识别到 GameID，无法按规则重命名。");
                    continue;
                }

                try
                {
                    string originalPath = game.Path;
                    string dir = Path.GetDirectoryName(originalPath);
                    string ext = Path.GetExtension(originalPath);

                    if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(ext))
                    {
                        fail++;
                        errors.Add($"{game.Title ?? game.GameId}: 无法解析原始路径或扩展名。");
                        continue;
                    }

                    // 文件夹名：中文名 [ID]，中文名为空时，用标题或 ID 替代
                    string displayName = !string.IsNullOrWhiteSpace(game.ChineseTitle)
                        ? game.ChineseTitle
                        : (!string.IsNullOrWhiteSpace(game.Title) ? game.Title : game.GameId);

                    // 替换非法字符
                    foreach (var c in Path.GetInvalidFileNameChars())
                    {
                        displayName = displayName.Replace(c, '_');
                    }

                    string folderName = $"{displayName} [{game.GameId}]";
                    string targetFolder = Path.Combine(dir, folderName);

                    if (!Directory.Exists(targetFolder))
                        Directory.CreateDirectory(targetFolder);

                    // 1) 分割 WBFS：需要处理 .wbfs/.wbf1~.wbf4
                    if (ext.Equals(".wbfs", StringComparison.OrdinalIgnoreCase))
                    {
                        string baseName = Path.GetFileNameWithoutExtension(originalPath);
                        var parts = new[] { ".wbfs", ".wbf1", ".wbf2", ".wbf3", ".wbf4" };

                        foreach (var partExt in parts)
                        {
                            string srcPart = Path.Combine(dir, baseName + partExt);
                            if (!File.Exists(srcPart)) continue;

                            // 新文件名：GameID.partExt（主文件是 GameID.wbfs，其他是 GameID.wbf1 等）
                            string destPartName = game.GameId + partExt;
                            string destPartPath = Path.Combine(targetFolder, destPartName);

                            if (!string.Equals(srcPart, destPartPath, StringComparison.OrdinalIgnoreCase))
                            {
                                File.Move(srcPart, destPartPath);
                            }

                            // 主 wbfs 更新路径
                            if (partExt.Equals(".wbfs", StringComparison.OrdinalIgnoreCase))
                            {
                                game.Path = destPartPath;
                            }
                        }
                    }
                    else
                    {
                        // 2) 普通单文件：直接重命名为 GameID.ext 并移动到目标文件夹
                        string destFileName = game.GameId + ext.ToLowerInvariant();
                        string destPath = Path.Combine(targetFolder, destFileName);

                        if (!string.Equals(originalPath, destPath, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Move(originalPath, destPath);
                        }

                        game.Path = destPath;
                    }

                    ok++;
                }
                catch (Exception ex)
                {
                    fail++;
                    errors.Add($"{game.Title ?? game.GameId ?? "(未知游戏)"}: 重命名失败: {ex.Message}");
                }
            }

            dgGames.Items.Refresh();

            string summary = $"重命名完成：成功 {ok} 个，失败 {fail} 个。";
            if (fail > 0 && errors.Count > 0)
            {
                MessageBox.Show(
                    summary + Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, errors.Take(5)) +
                    (errors.Count > 5 ? Environment.NewLine + "..." : string.Empty),
                    "游戏重命名（部分失败）",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(summary, "游戏重命名完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnCopyMenu_Click(object sender, RoutedEventArgs e)
        {
            if (btnCopyToDisk?.ContextMenu != null)
            {
                btnCopyToDisk.ContextMenu.PlacementTarget = btnCopyToDisk;
                btnCopyToDisk.ContextMenu.IsOpen = true;
            }
        }

        private void BtnCopyMenu_MouseEnter(object sender, MouseEventArgs e)
        {
            var btn = sender as Button;
            if (btn?.ContextMenu == null) return;
            if (!btn.ContextMenu.IsOpen)
            {
                btn.ContextMenu.PlacementTarget = btn;
                btn.ContextMenu.IsOpen = true;
            }
        }

        private void MenuCopyToDisk1_Click(object sender, RoutedEventArgs e) => CopySelectedGamesToDisk(GameListSource.Disk1);
        private void MenuCopyToDisk2_Click(object sender, RoutedEventArgs e) => CopySelectedGamesToDisk(GameListSource.Disk2);

        private void MenuConvertToWbfs_Click(object sender, RoutedEventArgs e)
        {
            ConvertSelectedGames("wbfs");
        }

        private void MenuConvertToIso_Click(object sender, RoutedEventArgs e)
        {
            ConvertSelectedGames("iso");
        }

        /// <summary>转换选中的游戏到指定格式（wbfs 或 iso）</summary>
        private void ConvertSelectedGames(string targetFormat)
        {
            var settings = SettingsManager.GetSettings();
            string witPath = settings.WitPath?.Trim();
            
            // 如果设置中没有配置或路径无效，尝试使用默认路径
            if (string.IsNullOrEmpty(witPath) || !File.Exists(witPath))
            {
                string[] defaultPaths = new string[]
                {
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wit", "wit.exe"),
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Dolphin-x64", "wit", "wit.exe"),
                    Path.Combine(@"C:\Program Files\Wiimm\WIT", "wit.exe"),
                    Path.Combine(@"C:\Program Files (x86)\Wiimm\WIT", "wit.exe")
                };
                
                foreach (string path in defaultPaths)
                {
                    if (File.Exists(path))
                    {
                        witPath = path;
                        settings.WitPath = witPath;
                        SettingsManager.UpdateSettings(settings);
                        break;
                    }
                }
                
                if (string.IsNullOrEmpty(witPath) || !File.Exists(witPath))
                {
                    var result = MessageBox.Show(
                        AppLanguage.L("请先在设置中配置 WIT 工具路径，或将 wit 文件夹放在程序同目录下！\n\n是否打开 WIT 下载页面？", 
                        "Please configure the WIT tool path in settings first, or place the wit folder in the program directory!\n\nDo you want to open the WIT download page?"),
                        AppLanguage.L("提示", "Tip"),
                        MessageBoxButton.YesNo, MessageBoxImage.Question);
                    
                    if (result == MessageBoxResult.Yes)
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo("https://wit.wiimm.de/") { UseShellExecute = true });
                        }
                        catch { }
                    }
                    return;
                }
            }

            var selectedGames = dgGames.SelectedItems.Cast<GameInfo>().ToList();
            if (selectedGames.Count == 0)
            {
                MessageBox.Show(AppLanguage.L("请先选择要转换的游戏！", "Please select games to convert first!"),
                    AppLanguage.L("提示", "Tip"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 让用户选择输出目录
            var dlg = new OpenFileDialog
            {
                Title = AppLanguage.L("选择输出目录", "Select Output Directory"),
                CheckFileExists = false,
                FileName = "选择文件夹",
                ValidateNames = false
            };
            
            // Windows 上使用对话框选择目录
            if (dlg.ShowDialog() == true)
            {
                string outputDir = Path.GetDirectoryName(dlg.FileName);
                if (string.IsNullOrEmpty(outputDir))
                {
                    MessageBox.Show(AppLanguage.L("请选择有效的输出目录！", "Please select a valid output directory!"),
                        AppLanguage.L("错误", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // 显示进度对话框
                var progressDialog = new ProgressDialog
                {
                    Owner = this
                };

                // 设置 OnLoaded 回调，确保对话框加载完成后再启动任务
                progressDialog.OnLoaded = () =>
                {
                    progressDialog.SetTotal(selectedGames.Count);

                    var cts = progressDialog.CancellationToken;

                    // 在后台线程执行转换
                    Task.Run(() =>
                    {
                        int successCount = 0;
                        try
                        {
                            foreach (var game in selectedGames)
                            {
                                if (cts.IsCancellationRequested)
                                {
                                    break;
                                }

                                // 更新状态文本（不增加进度计数）
                                Dispatcher.Invoke(() =>
                                {
                                    if (string.IsNullOrEmpty(game.Path) || !File.Exists(game.Path))
                                    {
                                        progressDialog.SetStatus(AppLanguage.L($"游戏《{game.Title}》路径无效，跳过转换。", $"Game {game.Title} has invalid path, skipping conversion."));
                                    }
                                    else
                                    {
                                        progressDialog.SetStatus(AppLanguage.L($"正在转换：{game.Title}", $"Converting: {game.Title}"));
                                    }
                                });

                                if (string.IsNullOrEmpty(game.Path) || !File.Exists(game.Path))
                                {
                                    progressDialog.IncrementProgress();
                                    continue;
                                }

                                string inputFile = game.Path;
                                string gameId = !string.IsNullOrEmpty(game.GameId) ? game.GameId : Path.GetFileNameWithoutExtension(inputFile);
                                if (gameId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || gameId == "." || gameId == "..")
                                {
                                    progressDialog.IncrementProgress("Invalid game ID");
                                    continue;
                                }
                                string outputFile = Path.Combine(outputDir, $"{gameId}.{targetFormat}");

                                if (string.Equals(Path.GetFullPath(inputFile), Path.GetFullPath(outputFile), StringComparison.OrdinalIgnoreCase))
                                {
                                    progressDialog.IncrementProgress(AppLanguage.L("跳过同一文件", "Skipped identical input/output path"));
                                    continue;
                                }

                                // 避免覆盖 - 需要在 UI 线程显示对话框
                                bool shouldSkip = false;
                                Dispatcher.Invoke(() =>
                                {
                                    if (File.Exists(outputFile))
                                    {
                                        var overwriteResult = MessageBox.Show(
                                            AppLanguage.L($"文件 {Path.GetFileName(outputFile)} 已存在，是否覆盖？", $"File {Path.GetFileName(outputFile)} already exists, overwrite?"),
                                            AppLanguage.L("确认", "Confirm"),
                                            MessageBoxButton.YesNo, MessageBoxImage.Question);
                                        if (overwriteResult == MessageBoxResult.No)
                                        {
                                            progressDialog.SetStatus(AppLanguage.L($"跳过：{game.Title}", $"Skipped: {game.Title}"));
                                            shouldSkip = true;
                                        }
                                    }
                                });

                                if (shouldSkip)
                                {
                                    progressDialog.IncrementProgress();
                                    continue;
                                }

                                try
                                {
                                    ProcessStartInfo psi = new ProcessStartInfo
                                    {
                                        FileName = witPath,
                                        Arguments = $"copy \"{inputFile}\" \"{outputFile}\"",
                                        UseShellExecute = false,
                                        CreateNoWindow = true,
                                        RedirectStandardOutput = true,
                                        RedirectStandardError = true
                                    };

                                    using (var process = Process.Start(psi))
                                    {
                                        var stdout = process.StandardOutput.ReadToEndAsync();
                                        var stderr = process.StandardError.ReadToEndAsync();
                                        // 轮询等待进程完成，支持取消
                                        while (!process.HasExited)
                                        {
                                            if (cts.IsCancellationRequested)
                                            {
                                                process.Kill();
                                                break;
                                            }
                                            System.Threading.Thread.Sleep(100);
                                        }

                                        process.WaitForExit();
                                        Task.WaitAll(stdout, stderr);
                                        if (process.ExitCode == 0 && !cts.IsCancellationRequested)
                                        {
                                            successCount++;
                                        }
                                        else if (!cts.IsCancellationRequested)
                                        {
                                            string error = stderr.Result;
                                            Dispatcher.Invoke(() =>
                                            {
                                                MessageBox.Show(AppLanguage.L($"转换失败：{error}", $"Conversion failed: {error}"),
                                                    AppLanguage.L("错误", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                                            });
                                        }
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Dispatcher.Invoke(() =>
                                    {
                                        MessageBox.Show(AppLanguage.L($"转换失败：{ex.Message}", $"Conversion failed: {ex.Message}"),
                                            AppLanguage.L("错误", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                                    });
                                }

                                // 转换完成后增加进度
                                progressDialog.IncrementProgress();
                            }
                        }
                        catch (Exception ex)
                        {
                            Dispatcher.Invoke(() => MessageBox.Show(ex.Message, "U-Wii-X Fusion", MessageBoxButton.OK, MessageBoxImage.Error));
                        }

                        // 关闭对话框并显示结果 - 需要在 UI 线程
                        Dispatcher.Invoke(() =>
                        {
                            progressDialog.Complete();
                            MessageBox.Show(
                                AppLanguage.L($"转换完成！成功：{successCount}/{selectedGames.Count}", $"Conversion completed! Success: {successCount}/{selectedGames.Count}"),
                                AppLanguage.L("提示", "Tip"), MessageBoxButton.OK, MessageBoxImage.Information);
                        });
                    });
                };

                progressDialog.ShowDialog();
            }
        }

        /// <summary>将选中游戏拷贝到磁盘1或磁盘2（如果目标已存在该ID则跳过）。</summary>
        private void CopySelectedGamesToDisk(GameListSource targetDisk)
        {
            if (targetDisk != GameListSource.Disk1 && targetDisk != GameListSource.Disk2)
                return;

            string targetRoot = targetDisk == GameListSource.Disk1 ? _disk1Root : _disk2Root;
            string diskName = targetDisk == GameListSource.Disk1 ? "磁盘1" : "磁盘2";

            if (string.IsNullOrWhiteSpace(targetRoot) || !Directory.Exists(targetRoot))
            {
                MessageBox.Show($"请先切换到 {diskName} 并在下拉框选择盘符。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 选中要拷贝的游戏
            try
            {
                dgGames.CommitEdit(DataGridEditingUnit.Cell, true);
                dgGames.CommitEdit(DataGridEditingUnit.Row, true);
            }
            catch { /* ignore */ }

            var toCopy = _scannedGames.Where(g => g.IsSelected).ToList();
            if (toCopy.Count == 0)
                toCopy = dgGames.SelectedItems.Cast<object>().OfType<GameInfo>().Distinct().ToList();

            if (toCopy.Count == 0)
            {
                MessageBox.Show("没有勾选或选中任何游戏。请先勾选复选框或选中行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 预先扫描目标磁盘已有的游戏ID，用于“存在则跳过”
            var existingIds = ScanDiskGameIds(targetRoot);

            int copied = 0;
            int skipped = 0;
            int failed = 0;
            var errors = new List<string>();

            string wiiDestRoot = Path.Combine(targetRoot, "wbfs");
            string ngcDestRoot = Path.Combine(targetRoot, "games");

            bool needWii = toCopy.Any(g => string.Equals(g.Platform, "Wii", StringComparison.OrdinalIgnoreCase));
            bool needNgc = toCopy.Any(IsNgcGame);

            if (needWii && !Directory.Exists(wiiDestRoot))
            {
                var ans = MessageBox.Show(
                    $"目标磁盘 {diskName} 下不存在 Wii 游戏目录 'wbfs'。\n是否创建该目录？",
                    "创建 wbfs 目录",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (ans != MessageBoxResult.Yes) return;
                Directory.CreateDirectory(wiiDestRoot);
            }

            if (needNgc && !Directory.Exists(ngcDestRoot))
            {
                var ans = MessageBox.Show(
                    $"目标磁盘 {diskName} 下不存在 NGC 游戏目录 'games'。\n是否创建该目录？",
                    "创建 games 目录",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (ans != MessageBoxResult.Yes) return;
                Directory.CreateDirectory(ngcDestRoot);
            }

            foreach (var game in toCopy)
            {
                string id = game.GameId;
                if (string.IsNullOrWhiteSpace(id))
                {
                    failed++;
                    errors.Add($"{game.Title ?? "(未知游戏)"}: 未识别到 GameID，无法拷贝。");
                    continue;
                }

                if (existingIds.Contains(id))
                {
                    skipped++;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(game.Path))
                {
                    failed++;
                    errors.Add($"{game.Title ?? id}: 源路径为空。");
                    continue;
                }
                string srcPath = game.Path;
                if (!File.Exists(srcPath) && !Directory.Exists(srcPath))
                {
                    failed++;
                    errors.Add($"{game.Title ?? id}: 源文件或目录不存在。");
                    continue;
                }

                try
                {
                    string ext = Path.GetExtension(srcPath);
                    string displayName = !string.IsNullOrWhiteSpace(game.ChineseTitle)
                        ? game.ChineseTitle
                        : (!string.IsNullOrWhiteSpace(game.Title) ? game.Title : id);

                    foreach (var c in Path.GetInvalidFileNameChars())
                        displayName = displayName.Replace(c, '_');

                    bool isNgc = IsNgcGame(game);
                    string baseRoot = isNgc ? ngcDestRoot : wiiDestRoot;
                    string folderName = $"{displayName} [{id}]";
                    string destFolder = Path.Combine(baseRoot, folderName);
                    if (!Directory.Exists(destFolder))
                        Directory.CreateDirectory(destFolder);

                    var sources = new List<string>();
                    if (isNgc)
                    {
                        // NGC：game.iso、disc2.iso、sys 目录
                        string srcDir = Path.GetDirectoryName(srcPath);
                        string extLower = ext.ToLowerInvariant();
                        if (string.IsNullOrEmpty(extLower))
                            extLower = ".iso";

                        string srcGame = srcPath;
                        if (!string.Equals(Path.GetFileName(srcPath), "game" + extLower, StringComparison.OrdinalIgnoreCase))
                        {
                            string altGame = Path.Combine(srcDir ?? string.Empty, "game" + extLower);
                            if (File.Exists(altGame))
                                srcGame = altGame;
                        }
                        sources.Add(srcGame);
                        string srcDisc2 = Path.Combine(srcDir ?? string.Empty, "disc2" + extLower);
                        if (File.Exists(srcDisc2))
                            sources.Add(srcDisc2);
                        string srcSysDir = Path.Combine(srcDir ?? string.Empty, "sys");
                        if (Directory.Exists(srcSysDir))
                            sources.Add(srcSysDir);
                    }
                    else if (ext.Equals(".wbfs", StringComparison.OrdinalIgnoreCase))
                    {
                        string srcDir = Path.GetDirectoryName(srcPath);
                        string baseName = Path.GetFileNameWithoutExtension(srcPath);
                        foreach (var partExt in new[] { ".wbfs", ".wbf1", ".wbf2", ".wbf3", ".wbf4" })
                        {
                            string partSrc = Path.Combine(srcDir, baseName + partExt);
                            if (File.Exists(partSrc))
                                sources.Add(partSrc);
                        }
                    }
                    else
                    {
                        sources.Add(srcPath);
                    }

                    if (sources.Count == 0)
                    {
                        failed++;
                        errors.Add($"{game.Title ?? id}: 未找到可拷贝的源文件。");
                        continue;
                    }

                    IntPtr hwnd = new WindowInteropHelper(this).Handle;
                    if (ShellCopyWithProgress(sources, destFolder, hwnd))
                    {
                        existingIds.Add(id);
                        copied++;
                    }
                    else
                    {
                        failed++;
                        errors.Add($"{game.Title ?? id}: 拷贝取消或失败。");
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    errors.Add($"{game.Title ?? id}: 拷贝失败: {ex.Message}");
                }
            }

            string summary = $"拷贝到 {diskName} 完成：成功 {copied} 个，跳过（已存在） {skipped} 个，失败 {failed} 个。";
            if (failed > 0 && errors.Count > 0)
            {
                MessageBox.Show(
                    summary + Environment.NewLine + Environment.NewLine +
                    string.Join(Environment.NewLine, errors.Take(5)) +
                    (errors.Count > 5 ? Environment.NewLine + "..." : string.Empty),
                    "拷贝完成（部分失败）",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show(summary, "拷贝完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnSaveList_Click(object sender, RoutedEventArgs e)
        {
            var selected = _scannedGames.Where(g => g.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("没有勾选任何游戏。请先勾选要保存的项。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
                var dlg = new SaveFileDialog
            {
                Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
                DefaultExt = "txt",
                FileName = "游戏列表.txt"
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                File.WriteAllLines(dlg.FileName, selected.Select(g => g.GameId ?? ""), System.Text.Encoding.UTF8);
                MessageBox.Show($"已保存 {selected.Count} 个游戏ID到：{dlg.FileName}", "保存列表", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnLoadList_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
                DefaultExt = "txt"
            };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var lines = File.ReadAllLines(dlg.FileName, System.Text.Encoding.UTF8);
                var ids = new HashSet<string>(lines.Select(l => l.Trim()).Where(l => !string.IsNullOrEmpty(l)), StringComparer.OrdinalIgnoreCase);
                int count = 0;
                foreach (var g in _scannedGames)
                {
                    if (ids.Contains(g.GameId ?? ""))
                    {
                        g.IsSelected = true;
                        count++;
                    }
                }
                dgGames.Items.Refresh();
                UpdateWiiListStatus();
                MessageBox.Show($"已根据文件勾选 {count} 个游戏（文件中共 {ids.Count} 个ID）。", "加载列表", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnExportSelectedCovers_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                dgGames.CommitEdit(DataGridEditingUnit.Cell, true);
                dgGames.CommitEdit(DataGridEditingUnit.Row, true);
            }
            catch { /* ignore */ }

            var selected = _scannedGames.Where(g => g.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(
                    AppLanguage.L("没有勾选任何游戏。请先勾选要导出封面的项。", "No games checked. Please check games to export covers."),
                    AppLanguage.L("提示", "Notice"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (string.IsNullOrEmpty(_coverPath))
            {
                MessageBox.Show(
                    AppLanguage.L("请先在设置中设置封面存储路径。", "Please set the cover storage path in Settings first."),
                    AppLanguage.L("提示", "Notice"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            string exportDir = WiiCoverExporter.PickExportDirectory(this);
            if (string.IsNullOrEmpty(exportDir)) return;

            var ids = selected
                .Select(g => g.GameId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToList();
            var result = WiiCoverExporter.ExportCovers(ids, _coverPath, exportDir);
            WiiCoverExporter.ShowResultMessage(result);
        }

        private void BtnRemoveSelected_Click(object sender, RoutedEventArgs e)
        {
            // 确保 DataGrid 内的勾选状态已提交（否则可能出现“刚勾选就点删除但未生效”）
            try
            {
                dgGames.CommitEdit(DataGridEditingUnit.Cell, true);
                dgGames.CommitEdit(DataGridEditingUnit.Row, true);
            }
            catch { /* ignore */ }

            // 兼容两种“选中”：1) 勾选复选框 2) 选中行
            var toRemove = _scannedGames.Where(g => g.IsSelected).ToList();
            if (toRemove.Count == 0)
            {
                toRemove = dgGames.SelectedItems.Cast<object>().OfType<GameInfo>().Distinct().ToList();
            }

            if (toRemove.Count == 0)
            {
                MessageBox.Show("没有勾选或选中任何游戏。请先勾选复选框或选中行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            if (MessageBox.Show(
                    $"确定要删除这 {toRemove.Count} 个游戏吗？\n\n" +
                    "此操作会删除对应的磁盘游戏文件，如果游戏所在文件夹变为空文件夹也会一并删除！\n\n" +
                    "请确认已经备份好重要数据。",
                    "确认删除（删除磁盘文件）",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;

            int okCount = 0;
            int failCount = 0;
            var errorList = new List<string>();

            foreach (var game in toRemove)
            {
                if (string.IsNullOrEmpty(game.Path))
                {
                    failCount++;
                    errorList.Add($"{game.Title ?? game.GameId ?? "(未知游戏)"}: 路径为空，无法删除。");
                    continue;
                }

                try
                {
                    string path = game.Path;
                    string dir = Path.GetDirectoryName(path);
                    string title = game.Title ?? game.GameId ?? Path.GetFileNameWithoutExtension(path);

                    // 1) 删除游戏文件（包含 .wbfs 分割文件）
                    if (path.EndsWith(".wbfs", StringComparison.OrdinalIgnoreCase))
                    {
                        string baseName = Path.GetFileNameWithoutExtension(path);
                        var parts = new[] { ".wbfs", ".wbf1", ".wbf2", ".wbf3", ".wbf4" };
                        foreach (var ext in parts)
                        {
                            string partPath = Path.Combine(dir, baseName + ext);
                            if (!File.Exists(partPath)) continue;
                            try
                            {
                                File.Delete(partPath);
                            }
                            catch (Exception exPart)
                            {
                                failCount++;
                                errorList.Add($"{title} ({ext}) 删除失败: {exPart.Message}");
                            }
                        }
                    }
                    else
                    {
                        if (File.Exists(path))
                        {
                            try
                            {
                                File.Delete(path);
                            }
                            catch (Exception exFile)
                            {
                                failCount++;
                                errorList.Add($"{title}: 删除文件失败: {exFile.Message}");
                            }
                        }
                    }

                    // 2) 如果所在目录已变成空文件夹，则尝试删除该目录
                    try
                    {
                        if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        {
                            if (!Directory.EnumerateFileSystemEntries(dir).Any())
                            {
                                Directory.Delete(dir, false);
                            }
                        }
                    }
                    catch
                    {
                        // 删除空目录失败不算致命错误，忽略即可
                    }

                    okCount++;
                    _scannedGames.Remove(game);
                }
                catch (Exception ex)
                {
                    failCount++;
                    errorList.Add($"{game.Title ?? game.GameId ?? "(未知游戏)"}: 删除时出错: {ex.Message}");
                }
            }

            foreach (var g in toRemove)
                _scannedGames.Remove(g);

            dgGames.Items.Refresh();
            UpdateGameCount();
            UpdateWiiListStatus();
            if (failCount > 0 && errorList.Count > 0)
            {
                MessageBox.Show(
                    $"成功删除 {okCount} 个游戏，{failCount} 个删除失败。\n\n" +
                    string.Join(Environment.NewLine, errorList.Take(5)) +
                    (errorList.Count > 5 ? Environment.NewLine + "..." : string.Empty),
                    "删除完成（部分失败）",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            else
            {
                MessageBox.Show($"已成功删除 {okCount} 个游戏及其磁盘文件。", "删除完成", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private static T FindVisualParent<T>(DependencyObject child) where T : DependencyObject
        {
            while (child != null)
            {
                if (child is T parent) return parent;
                child = VisualTreeHelper.GetParent(child);
            }
            return null;
        }

        private void DgGames_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            var row = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);
            if (row != null && row.Item is GameInfo)
            {
                if (!dgGames.SelectedItems.Cast<GameInfo>().Contains(row.Item))
                {
                    dgGames.SelectedItems.Clear();
                    dgGames.SelectedItems.Add(row.Item);
                }
            }
        }

        private void DgGames_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (dgGames.SelectedItem is GameInfo game)
            {
                UpdateGameVisuals(game);
                UpdateGameExtraInfo(game);
            }
            else
            {
                UpdateGameVisuals(null);
                UpdateGameExtraInfo(null);
            }
        }

        #region Wii U 游戏列表与详情

        private void DgGamesWiiU_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (dgGamesWiiU?.SelectedItem is GameInfo game)
            {
                UpdateWiiUGameVisuals(game);
                UpdateWiiUGameExtraInfo(game);
            }
            else
            {
                UpdateWiiUGameVisuals(null);
                UpdateWiiUGameExtraInfo(null);
            }
        }

        private void UpdateWiiUGameCount()
        {
            if (txtWiiUGameCount == null) return;
            int n = _wiiuGames?.Count ?? 0;
            var view = dgGamesWiiU != null ? CollectionViewSource.GetDefaultView(dgGamesWiiU.ItemsSource) : null;
            if (view != null)
                n = view.Cast<object>().Count();
            txtWiiUGameCount.Text = n > 0 ? $"共 {n} 款游戏" : "";
        }

        private void RefreshWiiUFilterOptions()
        {
            if (cmbWiiUGenreFilter == null || cmbWiiUControllerFilter == null || cmbWiiUPlayersFilter == null || _wiiuGames == null)
                return;

            _refreshingFilterOptions = true;
            try
            {
                string selectedGenre = GetComboDisplayValue(cmbWiiUGenreFilter) ?? "全部类别";
                string selectedController = GetComboDisplayValue(cmbWiiUControllerFilter) ?? "全部控制器";
                string selectedPlayers = GetComboDisplayValue(cmbWiiUPlayersFilter) ?? "全部人数";

                cmbWiiUGenreFilter.Items.Clear();
                cmbWiiUGenreFilter.Items.Add(new ComboBoxItem { Content = "全部类别" });
                cmbWiiUControllerFilter.Items.Clear();
                cmbWiiUControllerFilter.Items.Add(new ComboBoxItem { Content = "全部控制器" });
                cmbWiiUPlayersFilter.Items.Clear();
                cmbWiiUPlayersFilter.Items.Add(new ComboBoxItem { Content = "全部人数" });

                var genres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var controllers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var genre in BuiltinWiiUGenres) genres.Add(genre);
                foreach (var controller in BuiltinWiiUControllers) controllers.Add(controller);

                foreach (var game in _wiiuGames.Where(g => g != null))
                {
                    if (game.Genres != null)
                    {
                        foreach (var genre in game.Genres.Where(s => !string.IsNullOrWhiteSpace(s)))
                            genres.Add(genre.Trim());
                    }
                    if (game.Controllers != null)
                    {
                        foreach (var controller in game.Controllers.Where(s => !string.IsNullOrWhiteSpace(s)))
                            controllers.Add(controller.Trim());
                    }
                }

                foreach (var genre in genres.OrderBy(s => s))
                    cmbWiiUGenreFilter.Items.Add(new ComboBoxItem { Content = genre });
                foreach (var controller in controllers.OrderBy(s => s))
                    cmbWiiUControllerFilter.Items.Add(new ComboBoxItem { Content = controller });
                foreach (var p in Enumerable.Range(1, 8))
                    cmbWiiUPlayersFilter.Items.Add(new ComboBoxItem { Content = $"{p}人" });
                foreach (var p in _wiiuGames.Where(g => g != null && g.Players > 0).Select(g => g.Players).Distinct().OrderBy(v => v))
                {
                    string text = $"{p}人";
                    bool exists = cmbWiiUPlayersFilter.Items.OfType<ComboBoxItem>()
                        .Any(i => string.Equals(i.Content?.ToString(), text, StringComparison.OrdinalIgnoreCase));
                    if (!exists) cmbWiiUPlayersFilter.Items.Add(new ComboBoxItem { Content = text });
                }

                SelectComboByValue(cmbWiiUGenreFilter, selectedGenre, "全部类别");
                SelectComboByValue(cmbWiiUControllerFilter, selectedController, "全部控制器");
                SelectComboByValue(cmbWiiUPlayersFilter, selectedPlayers, "全部人数");
            }
            finally { _refreshingFilterOptions = false; }
        }

        private Func<GameInfo, bool> CreateWiiUFilter()
        {
            string genre = GetComboDisplayValue(cmbWiiUGenreFilter);
            string controller = GetComboDisplayValue(cmbWiiUControllerFilter);
            string playersText = GetComboDisplayValue(cmbWiiUPlayersFilter);
            string searchText = txtWiiUSearch?.Text?.Trim() ?? string.Empty;

            bool genreAll = string.IsNullOrWhiteSpace(genre) || genre == "全部类别";
            bool controllerAll = string.IsNullOrWhiteSpace(controller) || controller == "全部控制器";
            bool playersAll = string.IsNullOrWhiteSpace(playersText) || playersText == "全部人数";
            bool searchAll = string.IsNullOrWhiteSpace(searchText);
            if (genreAll && controllerAll && playersAll && searchAll) return game => true;

            int? players = null;
            if (!playersAll && playersText.EndsWith("人"))
            {
                string num = playersText.TrimEnd('人').Trim();
                if (int.TryParse(num, out int p) && p > 0)
                    players = p;
            }

            return game =>
            {
                bool genreMatch = genreAll || (game?.Genres != null && game.Genres.Any(g => string.Equals(g, genre, StringComparison.OrdinalIgnoreCase)));
                bool controllerMatch = controllerAll || (game?.Controllers != null && game.Controllers.Any(c => string.Equals(c, controller, StringComparison.OrdinalIgnoreCase)));
                bool playersMatch = playersAll || (game != null && game.Players == players);

                bool searchMatch = searchAll ||
                    (!string.IsNullOrWhiteSpace(game?.GameId) && game.GameId.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(game?.Title) && game.Title.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(game?.ChineseTitle) && game.ChineseTitle.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0);

                return genreMatch && controllerMatch && playersMatch && searchMatch;
            };
        }

        private void ApplyWiiUFilters()
        {
            if (_refreshingFilterOptions) return;
            _wiiuFilterTimer?.Stop();
            if (dgGamesWiiU == null || _wiiuGames == null) return;
            var view = CollectionViewSource.GetDefaultView(dgGamesWiiU.ItemsSource ?? _wiiuGames);
            if (view == null) return;
            var matches = CreateWiiUFilter();
            view.Filter = obj => matches(obj as GameInfo);
            UpdateWiiUGameCount();
        }

        private void CmbWiiUFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyWiiUFilters();
        }

        private void BtnWiiUFilterReset_Click(object sender, RoutedEventArgs e)
        {
            SelectComboByValue(cmbWiiUGenreFilter, "全部类别", "全部类别");
            SelectComboByValue(cmbWiiUControllerFilter, "全部控制器", "全部控制器");
            SelectComboByValue(cmbWiiUPlayersFilter, "全部人数", "全部人数");
            if (txtWiiUSearch != null) txtWiiUSearch.Text = string.Empty;
            ApplyWiiUFilters();
        }

        private void BtnWiiUSearch_Click(object sender, RoutedEventArgs e)
        {
            ApplyWiiUFilters();
        }

        private void BtnWiiUClearSearch_Click(object sender, RoutedEventArgs e)
        {
            if (txtWiiUSearch != null) txtWiiUSearch.Text = string.Empty;
            ApplyWiiUFilters();
        }

        private void TxtWiiUSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            ScheduleFilter(ref _wiiuFilterTimer, ApplyWiiUFilters);
        }

        private void BtnWiiUFilterToggle_Click(object sender, RoutedEventArgs e)
        {
            var content = pnlWiiUFilterContent;
            var arrow = arrowWiiUFilter;
            
            if (content.Visibility == Visibility.Collapsed)
            {
                content.Visibility = Visibility.Visible;
                arrow.Data = Geometry.Parse("M 4 0 L 0 4 L 8 4 Z");
            }
            else
            {
                content.Visibility = Visibility.Collapsed;
                arrow.Data = Geometry.Parse("M 0 4 L 4 8 L 8 4 Z");
            }
        }

        private void UpdateWiiUListStatus()
        {
            if (txtWiiUListStatus == null) return;
            int selCount = _wiiuGames?.Count(g => g.IsSelected) ?? 0;
            long selSize = _wiiuGames?.Where(g => g.IsSelected).Sum(g => g.Size) ?? 0;
            txtWiiUListStatus.Text = selCount > 0 ? $"  选中: {selCount} 个，共 {FormatSize(selSize)}" : "";
        }

        private void UpdateXboxGameCount()
        {
            if (txtXboxGameCount == null) return;
            int n = _xboxGames?.Count ?? 0;
            var view = dgGamesXbox != null ? CollectionViewSource.GetDefaultView(dgGamesXbox.ItemsSource) : null;
            if (view != null)
                n = view.Cast<object>().Count();
            txtXboxGameCount.Text = n > 0 ? $"共 {n} 款游戏" : "";
        }

        private void RefreshXboxFilterOptions()
        {
            if (cmbXboxCategoryFilter == null || _xboxGames == null) return;
            _refreshingFilterOptions = true;
            try
            {
                string selectedCategory = GetComboDisplayValue(cmbXboxCategoryFilter) ?? "全部类型";

                cmbXboxCategoryFilter.Items.Clear();
                cmbXboxCategoryFilter.Items.Add(new ComboBoxItem { Content = "全部类型" });

                var categories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (var c in _xboxTitlesDatabase?.GetCategories() ?? new List<string>())
                    {
                        if (!string.IsNullOrWhiteSpace(c)) categories.Add(c.Trim());
                    }
                }
                catch { }

                foreach (var g in _xboxGames.Where(g => g != null))
                {
                    if (g.Genres == null) continue;
                    foreach (var genre in g.Genres.Where(s => !string.IsNullOrWhiteSpace(s)))
                        categories.Add(genre.Trim());
                }

                foreach (var c in categories.OrderBy(s => s))
                    cmbXboxCategoryFilter.Items.Add(new ComboBoxItem { Content = c });

                SelectComboByValue(cmbXboxCategoryFilter, selectedCategory, "全部类型");
            }
            finally { _refreshingFilterOptions = false; }
        }

        private Func<GameInfo, bool> CreateXboxFilter()
        {
            string category = GetComboDisplayValue(cmbXboxCategoryFilter);
            string searchText = txtXboxSearch?.Text?.Trim() ?? string.Empty;
            
            bool all = string.IsNullOrWhiteSpace(category) || category == "全部类型";
            bool searchAll = string.IsNullOrWhiteSpace(searchText);
            if (all && searchAll) return game => true;
            
            return game =>
            {
                bool categoryMatch = all || (game?.Genres != null && game.Genres.Any(g => string.Equals(g, category, StringComparison.OrdinalIgnoreCase)));
                bool searchMatch = searchAll ||
                    (!string.IsNullOrWhiteSpace(game?.GameId) && game.GameId.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(game?.Title) && game.Title.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!string.IsNullOrWhiteSpace(game?.ChineseTitle) && game.ChineseTitle.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0);

                return categoryMatch && searchMatch;
            };
        }

        private void ApplyXboxFilters()
        {
            if (_refreshingFilterOptions) return;
            _xboxFilterTimer?.Stop();
            if (dgGamesXbox == null || _xboxGames == null) return;
            var view = CollectionViewSource.GetDefaultView(dgGamesXbox.ItemsSource ?? _xboxGames);
            if (view == null) return;
            var matches = CreateXboxFilter();
            view.Filter = obj => matches(obj as GameInfo);
            UpdateXboxGameCount();
        }

        private void CmbXboxFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ApplyXboxFilters();
        }

        private void BtnXboxFilterReset_Click(object sender, RoutedEventArgs e)
        {
            SelectComboByValue(cmbXboxCategoryFilter, "全部类型", "全部类型");
            if (txtXboxSearch != null) txtXboxSearch.Text = string.Empty;
            ApplyXboxFilters();
        }

        private void BtnXboxSearch_Click(object sender, RoutedEventArgs e)
        {
            ApplyXboxFilters();
        }

        private void BtnXboxClearSearch_Click(object sender, RoutedEventArgs e)
        {
            if (txtXboxSearch != null) txtXboxSearch.Text = string.Empty;
            ApplyXboxFilters();
        }

        private void TxtXboxSearch_TextChanged(object sender, TextChangedEventArgs e)
        {
            ScheduleFilter(ref _xboxFilterTimer, ApplyXboxFilters);
        }

        private void BtnXboxFilterToggle_Click(object sender, RoutedEventArgs e)
        {
            var content = pnlXboxFilterContent;
            var arrow = arrowXboxFilter;
            
            if (content.Visibility == Visibility.Collapsed)
            {
                content.Visibility = Visibility.Visible;
                arrow.Data = Geometry.Parse("M 4 0 L 0 4 L 8 4 Z");
            }
            else
            {
                content.Visibility = Visibility.Collapsed;
                arrow.Data = Geometry.Parse("M 0 4 L 4 8 L 8 4 Z");
            }
        }

        private void UpdateXboxListStatus()
        {
            if (txtXboxListStatus == null) return;
            int selCount = _xboxGames?.Count(g => g.IsSelected) ?? 0;
            long selSize = _xboxGames?.Where(g => g.IsSelected).Sum(g => g.Size) ?? 0;
            txtXboxListStatus.Text = selCount > 0 ? $"  选中: {selCount} 个，共 {FormatSize(selSize)}" : "";
        }

        private void UpdateWiiUGameVisuals(GameInfo game)
        {
            if (imgDiscCoverWiiU == null || img3DCoverWiiU == null) return;
            string basePath = !string.IsNullOrEmpty(_wiiuCoverPath) ? _wiiuCoverPath : _coverPath;
            if (game == null || string.IsNullOrEmpty(game.GameId) || string.IsNullOrEmpty(basePath))
            {
                imgDiscCoverWiiU.Source = null;
                img3DCoverWiiU.Source = null;
                return;
            }
            imgDiscCoverWiiU.Source = LoadBitmapOrNull(TryResolveCoverPath(game.GameId, "disc", basePath));
            img3DCoverWiiU.Source = LoadBitmapOrNull(TryResolveCoverPath(game.GameId, "3d", basePath));
        }

        private void UpdateWiiUGameExtraInfo(GameInfo game)
        {
            if (txtSynopsisWiiU == null || txtGameInfoWiiU == null) return;
            if (game == null)
            {
                txtSynopsisWiiU.Text = string.Empty;
                txtGameInfoWiiU.Text = string.Empty;
                return;
            }
            // 若列表项未含简介，尝试从数据库再取一次（合并 DB 的 synopsis）
            var dbGame = _wiiuDatabase?.GetGame(game.GameId);
            string synopsis = !string.IsNullOrWhiteSpace(game.Synopsis) ? game.Synopsis : dbGame?.Synopsis;
            if (!string.IsNullOrWhiteSpace(synopsis))
                txtSynopsisWiiU.Text = synopsis.Trim();
            else
                txtSynopsisWiiU.Text = "暂无简介。";

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"游戏ID: {game.GameId}");
            if (!string.IsNullOrWhiteSpace(game.Title)) sb.AppendLine($"游戏名称: {game.Title}");
            if (!string.IsNullOrWhiteSpace(game.ChineseTitle)) sb.AppendLine($"中文名称: {game.ChineseTitle}");
            if (!string.IsNullOrWhiteSpace(game.Platform)) sb.AppendLine($"平台: {game.Platform}");
            if (!string.IsNullOrWhiteSpace(game.Region)) sb.AppendLine($"区域: {game.Region}");
            if (game.Players > 0) sb.AppendLine($"玩家数量: {game.Players}");
            if (!string.IsNullOrWhiteSpace(game.Publisher)) sb.AppendLine($"发行商: {game.Publisher}");
            if (!string.IsNullOrWhiteSpace(game.Developer)) sb.AppendLine($"开发商: {game.Developer}");
            if (game.Controllers != null && game.Controllers.Any()) sb.AppendLine("控制器: " + string.Join(", ", game.Controllers));
            if (game.Genres != null && game.Genres.Any()) sb.AppendLine("游戏类型: " + string.Join(", ", game.Genres));
            if (game.Languages != null && game.Languages.Any()) sb.AppendLine("支持语言: " + string.Join(", ", game.Languages));
            txtGameInfoWiiU.Text = sb.ToString();
        }

        private void EnrichGameFromWiiUDatabase(GameInfo game, string gameId)
        {
            var dbGame = _wiiuDatabase?.GetGame(gameId);
            if (dbGame == null && gameId.Length > 6 && gameId.IndexOfAny(new[] { ' ', '[' }) > 0)
            {
                string extracted = gameId.Split(new[] { ' ', '[' }, 2)[0].Trim();
                if (extracted.Length >= 4 && extracted.Length <= 6)
                {
                    dbGame = _wiiuDatabase?.GetGame(extracted);
                    if (dbGame != null) game.GameId = extracted;
                }
            }
            if (dbGame != null)
            {
                game.GameId = dbGame.GameId; // TITLEID 列显示 wiiutdb.xml 的 <id> 值（如 AALP01）
                game.Title = dbGame.Title ?? game.Title;
                game.ChineseTitle = dbGame.ChineseTitle ?? string.Empty;
                game.Platform = dbGame.Platform ?? game.Platform;
                game.PlatformType = dbGame.PlatformType;
                game.Region = dbGame.Region;
                game.Players = dbGame.Players;
                game.Publisher = dbGame.Publisher;
                game.Developer = dbGame.Developer;
                game.Synopsis = dbGame.Synopsis;
                game.Controllers = new List<string>(dbGame.Controllers ?? new List<string>());
                game.Genres = new List<string>(dbGame.Genres ?? new List<string>());
                game.Languages = new List<string>(dbGame.Languages ?? new List<string>());
            }
            else
            {
                if (string.IsNullOrWhiteSpace(game.ChineseTitle)) game.ChineseTitle = string.Empty;
            }
        }

        private static string ExtractWiiUGameIdFromFileName(string baseName)
        {
            if (string.IsNullOrEmpty(baseName)) return null;
            // 纯 4~6 位字母数字视为 ID（如 AAFE01）
            if (baseName.Length >= 4 && baseName.Length <= 6 && baseName.All(c => char.IsLetterOrDigit(c)))
                return baseName.ToUpperInvariant();
            // 常见格式： "中文名 [ID]" 或 "ID.wud"
            int bracket = baseName.IndexOf('[');
            if (bracket >= 0)
            {
                int close = baseName.IndexOf(']', bracket);
                if (close > bracket + 1)
                {
                    string id = baseName.Substring(bracket + 1, close - bracket - 1).Trim();
                    if (id.Length >= 4 && id.Length <= 6 && id.All(c => char.IsLetterOrDigit(c)))
                        return id.ToUpperInvariant();
                }
            }
            return null;
        }

        private async Task ScanWiiUPathsAsync(IEnumerable<string> paths)
        {
            var roots = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var scanned = await RunScanAsync(() =>
            {
                var result = new List<GameInfo>();
                foreach (var path in roots) ScanWiiUDirectory(path, result);
                return result;
            }, txtWiiUListStatus);
            if (_mainWindowClosed || scanned == null) return;
            MergeScannedGames(_wiiuGames, scanned, false);
            RefreshWiiUFilterOptions();
            ApplyWiiUFilters();
            UpdateWiiUListStatus();
        }

        private void ScanWiiUDirectory(string path, List<GameInfo> result)
        {
            // 1) 扫描带 title.tmd 的游戏文件夹：本体(50000)/DLC(5000C)/更新(5000E) 合并为同一游戏大小
            ScanAndAddWiiUGamesFromTitleTmdFolders(path, result);

            // 2) 扫描单文件镜像 .wud / .wux / .rpx
            var exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".wud", ".wux", ".rpx" };
            foreach (string file in Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories))
            {
                if (!exts.Contains(Path.GetExtension(file))) continue;
                var game = _wiiuIdentifier.IdentifyGame(file);
                if (game == null) continue;
                string baseName = Path.GetFileNameWithoutExtension(file);
                string idForDb = game.GameId ?? ExtractWiiUGameIdFromFileName(baseName) ?? baseName;
                if (string.IsNullOrWhiteSpace(game.GameId)) game.GameId = idForDb;
                EnrichGameFromWiiUDatabase(game, idForDb);
                result.Add(game);
            }
        }

        /// <summary>
        /// 扫描包含 title.tmd 的游戏文件夹。递归查找所有子目录；title.tmd 可在文件夹根或 meta 子目录下。
        /// 50000=本体，5000C=DLC，5000E=更新；同一游戏（相同后 8 位）的本体+DLC+更新合并为一条，大小为三者之和。
        /// </summary>
        private void ScanAndAddWiiUGamesFromTitleTmdFolders(string parentPath, List<GameInfo> result)
        {
            const string titleTmdName = "title.tmd";
            var foldersWithTmd = new List<(string FolderPath, string TmdPath)>();

            try
            {
                CollectFoldersWithTitleTmd(parentPath, titleTmdName, foldersWithTmd);
            }
            catch { /* 无权限等 */ }

            if (foldersWithTmd.Count == 0) return;

            // 每个文件夹：路径、大小、Title ID、类型
            var entries = new List<(string FolderPath, long Size, string TitleIdHex, WiiUTitleTmdReader.WiiUContentType Type)>();
            foreach (var (folderPath, tmdPath) in foldersWithTmd)
            {
                if (!WiiUTitleTmdReader.TryReadTitleId(tmdPath, out string titleIdHex) || string.IsNullOrEmpty(titleIdHex))
                    continue;
                long size = GetDirectorySize(folderPath);
                var type = WiiUTitleTmdReader.GetContentType(titleIdHex);
                entries.Add((folderPath, size, titleIdHex, type));
            }

            // 按“同一游戏”分组：后 8 位十六进制相同则为一组
            var groups = entries
                .GroupBy(e => WiiUTitleTmdReader.GetGameUniqueSuffix(e.TitleIdHex), StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var group in groups)
            {
                long totalSize = group.Sum(e => e.Size);
                // 优先用本体(50000)的文件夹作为主路径和标题，否则用该组第一个
                var baseEntry = group.FirstOrDefault(e => e.Type == WiiUTitleTmdReader.WiiUContentType.Base);
                if (baseEntry.FolderPath == null)
                    baseEntry = group.First();
                string baseTitleId = WiiUTitleTmdReader.GetBaseTitleId(baseEntry.TitleIdHex);
                string title = Path.GetFileName(baseEntry.FolderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (title.Length > 4 && title[3] == '-' && char.IsDigit(title[0]))
                    title = title.Substring(4).Trim();

                // 优先用 wiiu_titles.json：TitleId → game_id、中文名、英文名、封面 ID 一致
                string displayGameId = baseTitleId;
                string chineseName = string.Empty;
                string englishName = title;
                var titlesEntry = _wiiuTitlesJsonLookup?.GetByTitleId(baseTitleId);
                if (titlesEntry != null && !string.IsNullOrEmpty(titlesEntry.GameId))
                {
                    displayGameId = titlesEntry.GameId;
                    chineseName = titlesEntry.ChineseName ?? string.Empty;
                    if (!string.IsNullOrWhiteSpace(titlesEntry.EnglishName))
                        englishName = titlesEntry.EnglishName;
                }
                else
                {
                    // 回退：wiiu_games.json → ProductCode → wiiutdb/gametitle 解析 game_id
                    var jsonEntry = _wiiuGamesJsonLookup?.GetByTitleId(baseTitleId);
                    if (jsonEntry != null)
                    {
                        string coverId = _wiiuDatabase?.ResolveGameIdFromProductCode(jsonEntry.ProductCode);
                        if (!string.IsNullOrEmpty(coverId))
                            displayGameId = coverId;
                    }
                }

                var game = new GameInfo
                {
                    GameId = displayGameId,
                    Title = englishName,
                    ChineseTitle = chineseName,
                    Platform = "Wii U",
                    PlatformType = "WiiU",
                    Path = baseEntry.FolderPath,
                    Size = totalSize,
                    Format = "文件夹",
                    Status = "已识别"
                };
                EnrichGameFromWiiUDatabase(game, displayGameId);
                if (titlesEntry != null)
                {
                    game.ChineseTitle = chineseName;
                    game.Title = englishName;
                }
                result.Add(game);
            }
        }

        /// <summary>递归收集所有包含 title.tmd 的文件夹。支持 title.tmd 在根或 meta 子目录下。</summary>
        private static void CollectFoldersWithTitleTmd(string dir, string titleTmdName, List<(string FolderPath, string TmdPath)> result)
        {
            try
            {
                string tmdInRoot = Path.Combine(dir, titleTmdName);
                if (File.Exists(tmdInRoot))
                {
                    result.Add((dir, tmdInRoot));
                    return; // 当前目录已是游戏目录，不再深入子目录（避免把 content 等子夹当游戏）
                }
                string metaTmd = Path.Combine(dir, "meta", titleTmdName);
                if (File.Exists(metaTmd))
                {
                    result.Add((dir, metaTmd));
                    return;
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    CollectFoldersWithTitleTmd(sub, titleTmdName, result);
                }
            }
            catch { /* 无权限等 */ }
        }

        private static long GetDirectorySize(string dir)
        {
            long total = 0;
            try
            {
                foreach (string file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
                {
                    try { total += new FileInfo(file).Length; }
                    catch { }
                }
            }
            catch { }
            return total;
        }

        private void BtnWiiUAddSource_Click(object sender, RoutedEventArgs e)
        {
            if (btnWiiUAddSource?.ContextMenu != null)
            {
                btnWiiUAddSource.ContextMenu.PlacementTarget = btnWiiUAddSource;
                btnWiiUAddSource.ContextMenu.IsOpen = true;
            }
        }

        private async void MenuWiiUAddDirectory_Click(object sender, RoutedEventArgs e)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择包含 Wii U 游戏的目录（含 title.tmd 的文件夹 或 .wud/.wux/.rpx 镜像）";
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    await ScanWiiUPathsAsync(new[] { dlg.SelectedPath });
            }
        }

        private async void MenuWiiUAddFile_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Title = "选择 Wii U 游戏文件",
                Filter = "Wii U 镜像 (*.wud;*.wux;*.rpx)|*.wud;*.wux;*.rpx|所有文件 (*.*)|*.*",
                Multiselect = true
            };
            if (ofd.ShowDialog() != true) return;
            await ScanWiiUPathsAsync(ofd.FileNames.Select(Path.GetDirectoryName).Where(Directory.Exists));
        }

        private void BtnWiiUSelect_Click(object sender, RoutedEventArgs e)
        {
            if (btnWiiUSelect?.ContextMenu != null)
            {
                btnWiiUSelect.ContextMenu.PlacementTarget = btnWiiUSelect;
                btnWiiUSelect.ContextMenu.IsOpen = true;
            }
        }

        private void BtnWiiUSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (_wiiuFilterTimer?.IsEnabled == true) ApplyWiiUFilters();
            var matches = CreateWiiUFilter();
            if (_wiiuGames == null) return;
            foreach (var g in _wiiuGames.Where(x => x != null))
                g.IsSelected = matches(g);
            dgGamesWiiU?.Items.Refresh();
            UpdateWiiUListStatus();
        }

        private void BtnWiiUInvertSelect_Click(object sender, RoutedEventArgs e)
        {
            if (_wiiuFilterTimer?.IsEnabled == true) ApplyWiiUFilters();
            var matches = CreateWiiUFilter();
            if (_wiiuGames == null) return;
            foreach (var g in _wiiuGames.Where(x => x != null && matches(x)))
                g.IsSelected = !g.IsSelected;
            dgGamesWiiU?.Items.Refresh();
            UpdateWiiUListStatus();
        }

        private void BtnWiiUClearSelect_Click(object sender, RoutedEventArgs e)
        {
            if (_wiiuGames == null) return;
            foreach (var g in _wiiuGames) g.IsSelected = false;
            dgGamesWiiU?.Items.Refresh();
            UpdateWiiUListStatus();
        }

        /// <summary>导出勾选游戏的 16 位 Title ID，每行一个，供 install/ID.txt 与 WUP Installer 使用。</summary>
        private void BtnWiiUExportSelectedTitleIds_Click(object sender, RoutedEventArgs e)
        {
            if (_wiiuGames == null || _wiiuGames.Count == 0)
            {
                MessageBox.Show("当前没有 Wii U 游戏列表。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var selected = _wiiuGames.Where(g => g != null && g.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("请先勾选要导出的游戏。", "导出 TITLEID", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var ids = new List<string>();
            var skipped = new List<string>();
            foreach (var game in selected)
            {
                string titleId = GetTitleIdFromGamePath(game.Path);
                if (string.IsNullOrEmpty(titleId))
                {
                    skipped.Add(string.IsNullOrEmpty(game.Title) ? game.Path : game.Title);
                    continue;
                }
                ids.Add(titleId.ToUpperInvariant());
            }

            ids = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (ids.Count == 0)
            {
                MessageBox.Show("所选游戏均无法从 title.tmd 读取 Title ID。", "导出 TITLEID", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "ID 列表 (ID.txt)|ID.txt|文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
                DefaultExt = "txt",
                FileName = "ID.txt"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                File.WriteAllLines(dlg.FileName, ids, Encoding.UTF8);
                string msg = $"已导出 {ids.Count} 个 Title ID 到：\n{dlg.FileName}";
                if (skipped.Count > 0)
                    msg += $"\n\n跳过 {skipped.Count} 项（无 title.tmd）：\n" + string.Join("\n", skipped.Take(5)) +
                           (skipped.Count > 5 ? "\n..." : "");
                MessageBox.Show(msg, "导出 TITLEID", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnWiiUSaveList_Click(object sender, RoutedEventArgs e)
        {
            var selected = _wiiuGames.Where(g => g.IsSelected).ToList();
            var exportList = selected.Count > 0 ? selected : _wiiuGames;
            if (exportList.Count == 0)
            {
                MessageBox.Show("当前没有可导出的 Wii U 游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
                DefaultExt = "txt",
                FileName = "WiiU_游戏列表.txt"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var ids = exportList
                    .Select(g => NormalizeGameId(g.GameId))
                    .Where(id => !string.IsNullOrEmpty(id))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                File.WriteAllLines(dlg.FileName, ids, Encoding.UTF8);
                MessageBox.Show($"已导出 {ids.Count} 个 Wii U 游戏ID到：{dlg.FileName}", "导出列表", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导出失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnWiiULoadList_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "文本文件 (*.txt)|*.txt|所有文件 (*.*)|*.*",
                DefaultExt = "txt"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                var ids = new HashSet<string>(
                    File.ReadAllLines(dlg.FileName, Encoding.UTF8)
                        .Select(NormalizeGameId)
                        .Where(id => !string.IsNullOrEmpty(id)),
                    StringComparer.OrdinalIgnoreCase);

                _wiiuImportedListIds.Clear();
                foreach (var id in ids) _wiiuImportedListIds.Add(id);

                int matched = 0;
                foreach (var game in _wiiuGames)
                {
                    bool hit = _wiiuImportedListIds.Contains(NormalizeGameId(game.GameId));
                    game.IsSelected = hit;
                    if (hit) matched++;
                }

                var duplicates = _wiiuGames
                    .GroupBy(g => NormalizeGameId(g.GameId), StringComparer.OrdinalIgnoreCase)
                    .Where(g => !string.IsNullOrEmpty(g.Key) && g.Count() > 1)
                    .ToList();

                dgGamesWiiU?.Items.Refresh();
                UpdateWiiUListStatus();

                MessageBox.Show(
                    $"导入完成：文件中 {ids.Count} 个ID。\n匹配当前列表 {matched} 个。\n当前列表重复ID {duplicates.Count} 个。",
                    "导入列表",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"导入失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnWiiUList_Click(object sender, RoutedEventArgs e)
        {
            if (btnWiiUList?.ContextMenu != null)
            {
                btnWiiUList.ContextMenu.PlacementTarget = btnWiiUList;
                btnWiiUList.ContextMenu.IsOpen = true;
            }
        }

        private void MenuWiiUListClear_Click(object sender, RoutedEventArgs e)
        {
            _wiiuGames?.Clear();
            dgGamesWiiU?.Items.Refresh();
            RefreshWiiUFilterOptions();
            ApplyWiiUFilters();
            UpdateWiiUGameCount();
            UpdateWiiUListStatus();
        }

        private void MenuWiiUListRefresh_Click(object sender, RoutedEventArgs e)
        {
            dgGamesWiiU?.Items.Refresh();
            RefreshWiiUFilterOptions();
            ApplyWiiUFilters();
            UpdateWiiUGameCount();
            UpdateWiiUListStatus();
        }

        private void BtnWiiURemoveSelected_Click(object sender, RoutedEventArgs e)
        {
            var toRemove = _wiiuGames.Where(g => g.IsSelected).ToList();
            if (toRemove.Count == 0)
            {
                MessageBox.Show("请先勾选要移除的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            foreach (var g in toRemove) _wiiuGames.Remove(g);
            dgGamesWiiU?.Items.Refresh();
            RefreshWiiUFilterOptions();
            ApplyWiiUFilters();
            UpdateWiiUGameCount();
            UpdateWiiUListStatus();
        }

        private void BtnWiiUGameQuery_Click(object sender, RoutedEventArgs e)
        {
            string coverPath = !string.IsNullOrEmpty(_wiiuCoverPath) ? _wiiuCoverPath : _coverPath;
            var queryWindow = new WiiUGameQueryWindow(coverPath)
            {
                Owner = this
            };
            ShowMainWindowToTray("U-Wii-X Fusion（Wii U 游戏查询中）");
            try
            {
                queryWindow.ShowDialog();
            }
            finally
            {
                RestoreMainWindowFromTray();
            }
        }

        private void MenuWiiUSearchGameVideo_Click(object sender, RoutedEventArgs e)
        {
            var game = dgGamesWiiU?.SelectedItem as GameInfo ?? _wiiuGames.FirstOrDefault(g => g.IsSelected);
            if (game == null) { MessageBox.Show("请先选中或勾选一个游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            string query = (game.Title ?? game.ChineseTitle ?? game.GameId) + " Wii U";
            try { Process.Start(new ProcessStartInfo("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query)) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("无法打开浏览器：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void MenuWiiUOpenGameLocation_Click(object sender, RoutedEventArgs e)
        {
            var game = dgGamesWiiU?.SelectedItem as GameInfo ?? _wiiuGames.FirstOrDefault(g => g.IsSelected);
            if (game == null || string.IsNullOrEmpty(game.Path)) { MessageBox.Show("请先选中或勾选一个游戏，且该游戏有路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            string folder = Path.GetDirectoryName(game.Path);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { MessageBox.Show("游戏所在目录不存在。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("无法打开文件夹：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void BtnWiiUCopy_Click(object sender, RoutedEventArgs e)
        {
            var selected = _wiiuGames.Where(g => g.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("请先勾选要拷贝的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择目标分区根目录（将拷贝到该分区下的 install 文件夹）";
                dlg.ShowNewFolderButton = true;
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return;
                string root = dlg.SelectedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string installPath = Path.Combine(root, "install");
                if (string.IsNullOrEmpty(root))
                    return;

                bool skipConsoleInstalled = false;
                HashSet<string> consoleInstalledTitleIds = null;
                string idInstalledPath = IdInstalledTxtReader.GetInstallFilePath(installPath);
                if (File.Exists(idInstalledPath))
                {
                    consoleInstalledTitleIds = IdInstalledTxtReader.LoadInstalledBaseTitleIds(idInstalledPath);
                }
                if (consoleInstalledTitleIds != null && consoleInstalledTitleIds.Count > 0)
                {
                    string idPrompt = AppLanguage.L(
                        $"检测到 install 目录下存在 {IdInstalledTxtReader.FileName}（WUP Installer 提取的已安装游戏列表，共 {consoleInstalledTitleIds.Count} 个 Title ID）。\n\n" +
                        "是否跳过主机上已安装的游戏？\n\n" +
                        "• 是：不拷贝列表中已在主机安装的游戏\n" +
                        "• 否：照常拷贝（仅根据 install 文件夹是否已存在判断）\n" +
                        "• 取消：放弃本次拷贝",
                        $"Found {IdInstalledTxtReader.FileName} under install ({consoleInstalledTitleIds.Count} Title IDs from WUP Installer).\n\n" +
                        "Skip games already installed on the console?\n\n" +
                        "• Yes: do not copy games listed as installed\n" +
                        "• No: copy as usual (only skip if folder already exists in install)\n" +
                        "• Cancel: abort this copy");
                    var idChoice = MessageBox.Show(
                        idPrompt,
                        AppLanguage.L("已安装游戏检测", "Installed games"),
                        MessageBoxButton.YesNoCancel,
                        MessageBoxImage.Question);
                    if (idChoice == MessageBoxResult.Cancel)
                        return;
                    if (idChoice == MessageBoxResult.Yes)
                        skipConsoleInstalled = true;
                }
                else
                {
                    consoleInstalledTitleIds = null;
                }

                var addedBaseIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // 本轮已加入 toCopy 的 base titleId，用于去重
                var toCopy = new List<GameInfo>();
                int alreadyInstalledCount = 0;
                int skippedByIdInstalledCount = 0;
                foreach (var game in selected)
                {
                    if (string.IsNullOrEmpty(game.Path)) continue;

                    if (skipConsoleInstalled && consoleInstalledTitleIds != null && consoleInstalledTitleIds.Count > 0
                        && TryGetWiiUBaseTitleIdFromGame(game, out string baseTitleId)
                        && IdInstalledTxtReader.IsBaseTitleInstalled(consoleInstalledTitleIds, baseTitleId))
                    {
                        skippedByIdInstalledCount++;
                        continue;
                    }

                    if (Directory.Exists(game.Path))
                    {
                        // 仅当该游戏的本体+DLC+升级档在 install 中全部存在时才跳过；任一部分缺失则加入 toCopy 用于补全
                        List<string> contentFolders = GetWiiUGameContentFolders(game.Path);
                        bool allContentExists = contentFolders.Count > 0 && contentFolders.All(f =>
                            Directory.Exists(Path.Combine(installPath, Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))));
                        if (allContentExists)
                        {
                            alreadyInstalledCount++;
                            continue;
                        }
                        string titleId = GetTitleIdFromGamePath(game.Path);
                        string baseKey = string.IsNullOrEmpty(titleId) ? null : WiiUTitleTmdReader.GetBaseTitleId(titleId).ToUpperInvariant();
                        if (!string.IsNullOrEmpty(baseKey) && addedBaseIds.Contains(baseKey))
                            continue; // 同一游戏（相同 base）已在 toCopy 中，避免重复
                        toCopy.Add(game);
                        if (!string.IsNullOrEmpty(baseKey))
                            addedBaseIds.Add(baseKey);
                    }
                    else if (File.Exists(game.Path))
                    {
                        string destFile = Path.Combine(installPath, Path.GetFileName(game.Path));
                        if (File.Exists(destFile))
                        {
                            alreadyInstalledCount++;
                            continue;
                        }
                        toCopy.Add(game);
                    }
                }

                var duplicateIdGroups = selected
                    .GroupBy(g => NormalizeGameId(g.GameId), StringComparer.OrdinalIgnoreCase)
                    .Where(g => !string.IsNullOrEmpty(g.Key) && g.Count() > 1)
                    .ToList();
                int importedInstalledCount = _wiiuImportedListIds.Count == 0
                    ? 0
                    : selected.Count(g => _wiiuImportedListIds.Contains(NormalizeGameId(g.GameId)));

                if (duplicateIdGroups.Count > 0 || alreadyInstalledCount > 0 || importedInstalledCount > 0)
                {
                    string warning =
                        $"检测结果：\n" +
                        $"- 选中总数: {selected.Count}\n" +
                        $"- 重复游戏ID组: {duplicateIdGroups.Count}\n" +
                        $"- 目标 install 已存在: {alreadyInstalledCount}\n" +
                        $"- 命中“已安装导入列表”: {importedInstalledCount}\n\n" +
                        "是否继续拷贝未安装的项目？";
                    if (MessageBox.Show(warning, "复制前检查", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                        return;
                }

                // 需占用空间：只统计本次将要拷贝的部分（已存在于 install 的文件夹不计入）
                long sizeToCopy = 0;
                foreach (var game in toCopy)
                {
                    if (Directory.Exists(game.Path))
                    {
                        var contentFolders = GetWiiUGameContentFolders(game.Path);
                        var toCopyFolders = contentFolders
                            .Where(f => !Directory.Exists(Path.Combine(installPath, Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))))
                            .ToList();
                        foreach (var f in toCopyFolders)
                            sizeToCopy += GetDirectorySize(f);
                    }
                    else if (File.Exists(game.Path))
                    {
                        try { sizeToCopy += new FileInfo(game.Path).Length; }
                        catch { }
                    }
                }

                long freeSpace = 0;
                try
                {
                    string driveRoot = Path.GetPathRoot(root);
                    if (!string.IsNullOrEmpty(driveRoot))
                    {
                        var di = new DriveInfo(driveRoot);
                        if (di.IsReady)
                            freeSpace = di.TotalFreeSpace;
                    }
                }
                catch { }

                string sizeStr = FormatSize(sizeToCopy);
                string freeStr = FormatSize(freeSpace);
                int skipCount = selected.Count - toCopy.Count;
                string msg = AppLanguage.L(
                    $"选中 {selected.Count} 个游戏，已跳过 {skipCount} 个，待拷贝 {toCopy.Count} 个，需占用 {sizeStr}。\n目标分区可用空间：{freeStr}。",
                    $"Selected {selected.Count}, skipped {skipCount}, to copy {toCopy.Count}, need {sizeStr}.\nFree space on target: {freeStr}.");
                if (skippedByIdInstalledCount > 0)
                {
                    msg += AppLanguage.L(
                        $"\n（其中主机 id_installed 已安装跳过 {skippedByIdInstalledCount} 个）",
                        $"\n({skippedByIdInstalledCount} skipped as installed on console per id_installed.txt)");
                }
                if (toCopy.Count == 0)
                {
                    MessageBox.Show(
                        AppLanguage.L("所选游戏均已存在或已在主机安装，无需拷贝。", "All selected games already exist or are installed on the console; nothing to copy."),
                        AppLanguage.L("提示", "Notice"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }
                if (freeSpace > 0 && sizeToCopy > freeSpace)
                {
                    MessageBox.Show(msg + "\n\n空间不足，无法拷贝。请选择其他分区或取消部分勾选。", "空间不足", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                if (MessageBox.Show(msg + "\n\n确定开始拷贝？", "确认拷贝", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;

                if (!Directory.Exists(installPath))
                    Directory.CreateDirectory(installPath);

                int copied = 0;
                int failed = 0;
                IntPtr hwndWiiU = new WindowInteropHelper(this).Handle;
                foreach (var game in toCopy)
                {
                    try
                    {
                        if (Directory.Exists(game.Path))
                        {
                            // 同一游戏可能包含本体 + DLC + 升级档；只拷贝 install 中尚不存在的部分，已存在的忽略（补全逻辑）
                            List<string> contentFolders = GetWiiUGameContentFolders(game.Path);
                            var toCopyFolders = contentFolders
                                .Where(f => !Directory.Exists(Path.Combine(installPath, Path.GetFileName(f.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))))
                                .ToList();
                            if (toCopyFolders.Count == 0)
                                continue; // 已全部存在，无需拷贝
                            if (ShellCopyWithProgress(toCopyFolders, installPath, hwndWiiU))
                                copied++;
                            else
                                failed++;
                        }
                        else if (File.Exists(game.Path))
                        {
                            string destFile = Path.Combine(installPath, Path.GetFileName(game.Path));
                            if (File.Exists(destFile))
                            {
                                failed++;
                                continue;
                            }
                            if (ShellCopyWithProgress(new List<string> { game.Path }, installPath, hwndWiiU))
                                copied++;
                            else
                                failed++;
                        }
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        System.Diagnostics.Debug.WriteLine($"WiiU copy failed: {game.Path} - {ex.Message}");
                    }
                }

                string summary = $"拷贝完成：成功 {copied} 个，失败 {failed} 个。";
                MessageBox.Show(summary, "拷贝完成", MessageBoxButton.OK, copied > 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
        }

        private static string GetTitleIdFromGamePath(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return null;
            string tmd = Path.Combine(folderPath, "title.tmd");
            if (File.Exists(tmd) && WiiUTitleTmdReader.TryReadTitleId(tmd, out string id))
                return id;
            tmd = Path.Combine(folderPath, "meta", "title.tmd");
            if (File.Exists(tmd) && WiiUTitleTmdReader.TryReadTitleId(tmd, out id))
                return id;
            return null;
        }

        /// <summary>从 WUP 文件夹 title.tmd 或 16 位 GameId 得到本体 Title ID（00050000xxxxxxxx）。</summary>
        private static bool TryGetWiiUBaseTitleIdFromGame(GameInfo game, out string baseTitleId)
        {
            baseTitleId = null;
            if (game == null || string.IsNullOrEmpty(game.Path))
                return false;

            if (Directory.Exists(game.Path))
            {
                string titleId = GetTitleIdFromGamePath(game.Path);
                if (!string.IsNullOrEmpty(titleId))
                {
                    baseTitleId = WiiUTitleTmdReader.GetBaseTitleId(titleId).ToUpperInvariant();
                    return true;
                }
            }

            string gid = NormalizeGameId(game.GameId);
            if (gid.Length == 16 && gid.StartsWith("0005", StringComparison.OrdinalIgnoreCase))
            {
                baseTitleId = WiiUTitleTmdReader.GetBaseTitleId(gid).ToUpperInvariant();
                return true;
            }

            return false;
        }

        /// <summary>收集同一游戏的本体 + DLC + 升级档文件夹（与扫描时分组规则一致：相同后 8 位 Title ID）。</summary>
        /// <param name="baseGameFolderPath">本体所在文件夹路径（列表中的 game.Path）</param>
        /// <returns>包含本体、DLC、升级档的完整文件夹列表，若无法识别则只返回本体路径</returns>
        private static List<string> GetWiiUGameContentFolders(string baseGameFolderPath)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(baseGameFolderPath) || !Directory.Exists(baseGameFolderPath))
                return result;

            string baseTmd = Path.Combine(baseGameFolderPath, "title.tmd");
            string metaTmd = Path.Combine(baseGameFolderPath, "meta", "title.tmd");
            string tmdPath = File.Exists(baseTmd) ? baseTmd : (File.Exists(metaTmd) ? metaTmd : null);
            if (tmdPath == null || !WiiUTitleTmdReader.TryReadTitleId(tmdPath, out string baseTitleId) || string.IsNullOrEmpty(baseTitleId))
            {
                result.Add(baseGameFolderPath);
                return result;
            }

            string suffix = WiiUTitleTmdReader.GetGameUniqueSuffix(baseTitleId);
            if (string.IsNullOrEmpty(suffix))
            {
                result.Add(baseGameFolderPath);
                return result;
            }

            string parentDir = Path.GetDirectoryName(baseGameFolderPath);
            if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir))
            {
                result.Add(baseGameFolderPath);
                return result;
            }

            try
            {
                foreach (string subDir in Directory.GetDirectories(parentDir))
                {
                    string titleId = GetTitleIdFromGamePath(subDir);
                    if (string.IsNullOrEmpty(titleId)) continue;
                    if (!string.Equals(WiiUTitleTmdReader.GetGameUniqueSuffix(titleId), suffix, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var type = WiiUTitleTmdReader.GetContentType(titleId);
                    if (type != WiiUTitleTmdReader.WiiUContentType.Base &&
                        type != WiiUTitleTmdReader.WiiUContentType.Dlc &&
                        type != WiiUTitleTmdReader.WiiUContentType.Update)
                        continue;
                    result.Add(subDir);
                }
            }
            catch { /* 无权限等 */ }

            if (result.Count == 0)
                result.Add(baseGameFolderPath);
            return result;
        }

        private static HashSet<string> GetExistingTitleIdsInInstall(string installPath)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!Directory.Exists(installPath)) return set;
            try
            {
                foreach (string subDir in Directory.GetDirectories(installPath))
                {
                    string id = GetTitleIdFromGamePath(subDir);
                    if (!string.IsNullOrEmpty(id))
                        set.Add(id.ToUpperInvariant());
                }
            }
            catch { }
            return set;
        }

        #endregion

        #region Xbox 360 游戏管理

        private void BtnXboxAddSource_Click(object sender, RoutedEventArgs e)
        {
            if (btnXboxAddSource?.ContextMenu != null)
            {
                btnXboxAddSource.ContextMenu.PlacementTarget = btnXboxAddSource;
                btnXboxAddSource.ContextMenu.IsOpen = true;
            }
        }

        private async void MenuXboxAddFile_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Title = "选择 Xbox 360 游戏文件",
                Filter = "Xbox 360 游戏 (*.iso;*.xex;*.god)|*.iso;*.xex;*.god|所有文件 (*.*)|*.*",
                Multiselect = true
            };
            if (ofd.ShowDialog() != true) return;
            var files = ofd.FileNames;
            var scanned = await RunScanAsync(() =>
            {
                var result = new List<GameInfo>();
                foreach (var path in files)
                {
                    if (!File.Exists(path)) continue;
                    var game = _xboxIdentifier.IdentifyGame(path);
                    if (game == null) continue;
                    EnrichXboxGameFromDatabase(game);
                    result.Add(game);
                }
                return result;
            }, txtXboxListStatus);
            if (_mainWindowClosed || scanned == null) return;
            MergeScannedGames(_xboxGames, scanned, false);
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            UpdateXboxGameCount();
            UpdateXboxListStatus();
        }

        private async void MenuXboxAddDirectory_Click(object sender, RoutedEventArgs e)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择包含 Xbox 360 游戏的目录";
                var lastPath = SettingsManager.GetSettings().LastXboxScanPath;
                if (!string.IsNullOrEmpty(lastPath) && Directory.Exists(lastPath))
                    dlg.SelectedPath = lastPath;
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                var path = dlg.SelectedPath;
                SettingsManager.GetSettings().LastXboxScanPath = path;
                SettingsManager.SaveSettings();
                await ScanAndAddXboxGamesFromDirectory(path);
            }
        }

        private async Task ScanAndAddXboxGamesFromDirectory(string dir)
        {
            var scanned = await RunScanAsync(() =>
            {
                var result = new List<GameInfo>();
                var addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var path in Directory.EnumerateFiles(dir, "*.iso", SearchOption.AllDirectories))
                {
                    var game = _xboxIdentifier.IdentifyGame(path);
                    if (game == null || !addedPaths.Add(path)) continue;
                    EnrichXboxGameFromDatabase(game);
                    result.Add(game);
                }
                ScanXboxGameFolders(dir, addedPaths, result);
                return result;
            }, txtXboxListStatus);
            if (_mainWindowClosed || scanned == null) return;
            MergeScannedGames(_xboxGames, scanned, false);
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            UpdateXboxListStatus();
        }

        private void ScanXboxGameFolders(string currentDir, HashSet<string> addedPaths, List<GameInfo> result)
        {
            if (string.IsNullOrEmpty(currentDir) || !Directory.Exists(currentDir)) return;
            try
            {
                if (Xbox360GameIdentifier.IsXbox360GameFolder(currentDir))
                {
                    var game = _xboxIdentifier.IdentifyGame(currentDir);
                    if (game != null && addedPaths.Add(currentDir))
                    {
                        EnrichXboxGameFromDatabase(game);
                        result.Add(game);
                    }
                    return; // 已是游戏目录，不再深入子目录
                }
                foreach (var sub in Directory.EnumerateDirectories(currentDir))
                {
                    ScanXboxGameFolders(sub, addedPaths, result);
                }
            }
            catch { }
        }

        private void EnrichXboxGameFromDatabase(GameInfo game)
        {
            if (_xboxTitlesDatabase == null || string.IsNullOrEmpty(game.GameId)) return;
            var entry = _xboxTitlesDatabase.GetByTitleId(game.GameId);
            if (entry != null)
            {
                if (!string.IsNullOrEmpty(entry.ChineseName)) game.ChineseTitle = entry.ChineseName;
                if (!string.IsNullOrEmpty(entry.Name)) game.Title = entry.Name;
                if (!string.IsNullOrWhiteSpace(entry.Category))
                    game.Genres = new List<string> { entry.Category.Trim() };
            }
        }

        private void BtnXboxSelect_Click(object sender, RoutedEventArgs e)
        {
            if (btnXboxSelect?.ContextMenu != null)
            {
                btnXboxSelect.ContextMenu.PlacementTarget = btnXboxSelect;
                btnXboxSelect.ContextMenu.IsOpen = true;
            }
        }

        private void BtnXboxSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (_xboxFilterTimer?.IsEnabled == true) ApplyXboxFilters();
            var matches = CreateXboxFilter();
            if (_xboxGames == null) return;
            foreach (var g in _xboxGames.Where(x => x != null))
                g.IsSelected = matches(g);
            dgGamesXbox?.Items.Refresh();
            UpdateXboxListStatus();
        }

        private void BtnXboxInvertSelect_Click(object sender, RoutedEventArgs e)
        {
            if (_xboxFilterTimer?.IsEnabled == true) ApplyXboxFilters();
            var matches = CreateXboxFilter();
            if (_xboxGames == null) return;
            foreach (var g in _xboxGames.Where(x => x != null && matches(x)))
                g.IsSelected = !g.IsSelected;
            dgGamesXbox?.Items.Refresh();
            UpdateXboxListStatus();
        }

        private void BtnXboxClearSelect_Click(object sender, RoutedEventArgs e)
        {
            if (_xboxGames == null) return;
            foreach (var g in _xboxGames) g.IsSelected = false;
            dgGamesXbox?.Items.Refresh();
            UpdateXboxListStatus();
        }

        private void BtnXboxRemoveSelected_Click(object sender, RoutedEventArgs e)
        {
            var toRemove = _xboxGames.Where(g => g.IsSelected).ToList();
            if (toRemove.Count == 0)
            {
                MessageBox.Show("请先勾选要移除的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            foreach (var g in toRemove) _xboxGames.Remove(g);
            dgGamesXbox?.Items.Refresh();
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            UpdateXboxGameCount();
            UpdateXboxListStatus();
        }

        private void BtnXboxList_Click(object sender, RoutedEventArgs e)
        {
            if (btnXboxList?.ContextMenu != null)
            {
                btnXboxList.ContextMenu.PlacementTarget = btnXboxList;
                btnXboxList.ContextMenu.IsOpen = true;
            }
        }

        private void MenuXboxListClear_Click(object sender, RoutedEventArgs e)
        {
            _xboxGames?.Clear();
            dgGamesXbox?.Items.Refresh();
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            UpdateXboxGameCount();
            UpdateXboxListStatus();
        }

        private void MenuXboxListRefresh_Click(object sender, RoutedEventArgs e)
        {
            dgGamesXbox?.Items.Refresh();
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            UpdateXboxGameCount();
            UpdateXboxListStatus();
        }

        private void BtnXboxCopy_Click(object sender, RoutedEventArgs e)
        {
            var selected = _xboxGames.Where(g => g.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("请先勾选要拷贝的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.Description = "选择拷贝目标目录";
                if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                string destDir = dlg.SelectedPath;
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int copied = 0;
                foreach (var game in selected)
                {
                    if (string.IsNullOrEmpty(game.Path) || (!File.Exists(game.Path) && !Directory.Exists(game.Path))) continue;
                    if (ShellCopyWithProgress(new List<string> { game.Path }, destDir, hwnd)) copied++;
                }
                MessageBox.Show($"拷贝完成：成功 {copied} 个。", "拷贝", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnXboxGameQuery_Click(object sender, RoutedEventArgs e)
        {
            var queryWindow = new Xbox360GameQueryWindow(_xboxCoverPath) { Owner = this };
            ShowMainWindowToTray("U-Wii-X Fusion（Xbox 360 游戏查询中）");
            try
            {
                queryWindow.ShowDialog();
            }
            finally
            {
                RestoreMainWindowFromTray();
            }
        }

        private void BtnXboxFtp_Click(object sender, RoutedEventArgs e)
        {
            var ftpWindow = new Xbox360FtpWindow { Owner = this };
            ftpWindow.ShowDialog();
        }

        private void BtnXboxAddToDb_Click(object sender, RoutedEventArgs e)
        {
            AddSelectedXboxGamesToDatabase();
        }

        private void MenuXboxAddToDb_Click(object sender, RoutedEventArgs e)
        {
            AddSelectedXboxGamesToDatabase();
        }

        private void AddSelectedXboxGamesToDatabase()
        {
            var game = dgGamesXbox?.SelectedItem as GameInfo ?? _xboxGames.FirstOrDefault(g => g.IsSelected);
            if (game == null)
            {
                MessageBox.Show("请先选中或勾选一个游戏，再添加到数据库。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string titleId = game.GameId ?? Path.GetFileNameWithoutExtension(game.Path ?? "").Trim();
            string name = game.Title ?? "";
            string chineseName = game.ChineseTitle ?? "";
            var dlg = new Xbox360AddToDbDialog(titleId, name, chineseName) { Owner = this };
            if (dlg.ShowDialog() != true) return;
            _xboxTitlesDatabase?.AddOrUpdate(dlg.TitleId, dlg.GameName, dlg.ChineseName);
            if (!string.IsNullOrEmpty(dlg.ChineseName)) game.ChineseTitle = dlg.ChineseName;
            if (!string.IsNullOrEmpty(dlg.GameName)) game.Title = dlg.GameName;
            if (!string.IsNullOrEmpty(dlg.TitleId)) game.GameId = dlg.TitleId;
            EnrichXboxGameFromDatabase(game);
            dgGamesXbox?.Items.Refresh();
            RefreshXboxFilterOptions();
            ApplyXboxFilters();
            MessageBox.Show("已添加到 Xbox 360 游戏数据库。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void MenuXboxOpenGameLocation_Click(object sender, RoutedEventArgs e)
        {
            var game = dgGamesXbox?.SelectedItem as GameInfo ?? _xboxGames.FirstOrDefault(g => g.IsSelected);
            if (game == null || string.IsNullOrEmpty(game.Path)) { MessageBox.Show("请先选中或勾选一个游戏，且该游戏有路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information); return; }
            string folder = File.Exists(game.Path) ? Path.GetDirectoryName(game.Path) : game.Path;
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { MessageBox.Show("游戏所在目录不存在。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning); return; }
            try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("无法打开文件夹：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void BtnXboxDownloadCover_Click(object sender, RoutedEventArgs e)
        {
            DownloadXboxCoversForSelected();
        }

        private void MenuXboxDownloadCover_Click(object sender, RoutedEventArgs e)
        {
            DownloadXboxCoversForSelected();
        }

        private async void DownloadXboxCoversForSelected()
        {
            string basePath = !string.IsNullOrEmpty(_xboxCoverPath) ? _xboxCoverPath : _coverPath;
            if (string.IsNullOrEmpty(basePath) || !Directory.Exists(basePath))
            {
                MessageBox.Show("请先在设置中设置 Xbox 360 封面路径或通用封面存储路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var toDownload = _xboxGames.Where(g => g.IsSelected).ToList();
            if (toDownload.Count == 0)
            {
                var game = dgGamesXbox?.SelectedItem as GameInfo;
                if (game != null) toDownload.Add(game);
            }
            if (toDownload.Count == 0)
            {
                MessageBox.Show("请先选中或勾选要下载封面的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            int total = toDownload.Count;
            int ok = 0, fail = 0;
            if (progressXboxCover != null) { progressXboxCover.Visibility = Visibility.Visible; progressXboxCover.Value = 0; progressXboxCover.Maximum = total; }
            SetXboxStatus($"正在下载封面 0/{total}...");
            try
            {
                for (int i = 0; i < toDownload.Count; i++)
                {
                    var game = toDownload[i];
                    int current = i + 1;
                    bool success = false;
                    await System.Threading.Tasks.Task.Run(() =>
                    {
                        if (string.IsNullOrEmpty(game.GameId)) return;
                        string xboxDir = Path.Combine(basePath, "xbox");
                        string savePath = Path.Combine(xboxDir, game.GameId + ".png");
                        success = Xbox360CoverDownloader.DownloadCover(game.GameId, savePath);
                    });
                    if (success) ok++; else if (!string.IsNullOrEmpty(game.GameId)) fail++;
                    Dispatcher.Invoke(() =>
                    {
                        if (progressXboxCover != null) progressXboxCover.Value = current;
                        SetXboxStatus($"正在下载封面 {current}/{total}（成功 {ok}，失败 {fail}）");
                    });
                }
                await Dispatcher.InvokeAsync(() =>
                {
                    if (progressXboxCover != null) { progressXboxCover.Visibility = Visibility.Collapsed; progressXboxCover.Value = 0; progressXboxCover.Maximum = 100; }
                    if (ok > 0)
                    {
                        var sel = dgGamesXbox?.SelectedItem as GameInfo;
                        UpdateXboxCover(sel);
                    }
                    SetXboxStatus(dgGamesXbox?.SelectedItem is GameInfo g ? $"{g.Title ?? g.GameId}" : "选中游戏显示详情");
                });
            }
            catch (Exception ex)
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    if (progressXboxCover != null) { progressXboxCover.Visibility = Visibility.Collapsed; }
                    SetXboxStatus("下载出错");
                });
                MessageBox.Show($"下载封面时出错：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            MessageBox.Show($"下载完成：成功 {ok} 个，失败 {fail} 个。", "下载封面", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private async void DownloadWiiCoversForSelected()
        {
            if (string.IsNullOrEmpty(_coverPath) || !Directory.Exists(_coverPath))
            {
                MessageBox.Show("请先在设置中设置封面存储路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var toDownload = _scannedGames.Where(g => g.IsSelected).ToList();
            if (toDownload.Count == 0)
            {
                var game = dgGames?.SelectedItem as GameInfo;
                if (game != null) toDownload.Add(game);
            }
            if (toDownload.Count == 0)
            {
                MessageBox.Show("请先选中或勾选要下载封面的游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int total = toDownload.Count;
            int ok = 0, fail = 0;
            txtWiiListStatus.Text = $"  正在为 {total} 个游戏下载封面...";

            try
            {
                for (int i = 0; i < toDownload.Count; i++)
                {
                    var game = toDownload[i];
                    int current = i + 1;
                    bool success = false;
                    await System.Threading.Tasks.Task.Run(() =>
                    {
                        if (string.IsNullOrEmpty(game.GameId)) return;
                        success = Core.WiiCoverDownloader.DownloadWiiCovers(game.GameId, _coverPath);
                    });
                    if (success) ok++; else if (!string.IsNullOrEmpty(game.GameId)) fail++;
                    txtWiiListStatus.Text = $"  正在下载封面 {current}/{total}（成功 {ok}，失败 {fail}）";
                }

                if (ok > 0)
                {
                    var sel = dgGames?.SelectedItem as GameInfo;
                    UpdateGameVisuals(sel);
                }

                MessageBox.Show($"Wii 封面下载完成：成功 {ok} 个，失败 {fail} 个。", "下载封面", MessageBoxButton.OK, MessageBoxImage.Information);
                UpdateWiiListStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show("下载 Wii 封面时出错：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnWiiUDownloadCovers_Click(object sender, RoutedEventArgs e)
        {
            DownloadWiiUCoversForSelected();
        }

        private async void DownloadWiiUCoversForSelected()
        {
            string basePath = !string.IsNullOrEmpty(_wiiuCoverPath) ? _wiiuCoverPath : _coverPath;
            if (string.IsNullOrEmpty(basePath) || !Directory.Exists(basePath))
            {
                MessageBox.Show("请先在设置中设置 Wii U 封面路径或通用封面存储路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var toDownload = _wiiuGames.Where(g => g.IsSelected).ToList();
            if (toDownload.Count == 0)
            {
                var game = dgGamesWiiU?.SelectedItem as GameInfo;
                if (game != null) toDownload.Add(game);
            }
            if (toDownload.Count == 0)
            {
                MessageBox.Show("请先选中或勾选要下载封面的 Wii U 游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            int total = toDownload.Count;
            int ok = 0, fail = 0;
            if (txtWiiUListStatus != null)
                txtWiiUListStatus.Text = $"  正在为 {total} 个 Wii U 游戏下载封面...";

            try
            {
                for (int i = 0; i < toDownload.Count; i++)
                {
                    var game = toDownload[i];
                    int current = i + 1;
                    bool success = false;
                    await System.Threading.Tasks.Task.Run(() =>
                    {
                        if (string.IsNullOrEmpty(game.GameId)) return;
                        success = Core.WiiCoverDownloader.DownloadWiiUCovers(game.GameId, basePath);
                    });
                    if (success) ok++; else if (!string.IsNullOrEmpty(game.GameId)) fail++;
                    if (txtWiiUListStatus != null)
                        txtWiiUListStatus.Text = $"  正在下载封面 {current}/{total}（成功 {ok}，失败 {fail}）";
                }

                if (ok > 0)
                {
                    var sel = dgGamesWiiU?.SelectedItem as GameInfo;
                    UpdateWiiUGameVisuals(sel);
                }

                MessageBox.Show($"Wii U 封面下载完成：成功 {ok} 个，失败 {fail} 个。", "下载封面", MessageBoxButton.OK, MessageBoxImage.Information);
                UpdateWiiUListStatus();
            }
            catch (Exception ex)
            {
                MessageBox.Show("下载 Wii U 封面时出错：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SetXboxStatus(string text)
        {
            if (txtXboxStatus != null) txtXboxStatus.Text = text ?? "";
        }

        private void DgGamesXbox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var game = dgGamesXbox?.SelectedItem as GameInfo;
            if (txtSynopsisXbox != null) txtSynopsisXbox.Text = game?.Synopsis ?? "";
            if (txtGameInfoXbox != null)
            {
                if (game == null) txtGameInfoXbox.Text = "";
                else txtGameInfoXbox.Text = $"游戏ID: {game.GameId}\n游戏名称: {game.Title}\n中文名称: {game.ChineseTitle}\n格式: {game.Format}\n大小: {game.FormattedSize}";
            }
            UpdateXboxCover(game);
            if (txtXboxStatus != null) txtXboxStatus.Text = game != null ? $"{game.Title ?? game.GameId}" : "选中游戏显示详情";
        }

        private void UpdateXboxCover(GameInfo game)
        {
            if (imgCoverXbox == null) return;
            if (game == null || string.IsNullOrEmpty(game.GameId))
            {
                imgCoverXbox.Source = null;
                return;
            }
            string basePath = !string.IsNullOrEmpty(_xboxCoverPath) ? _xboxCoverPath : _coverPath;
            string coverPath = TryResolveCoverPath(game.GameId, "xbox", basePath);
            imgCoverXbox.Source = LoadBitmapOrNull(coverPath);
        }

        #endregion

        private void MenuSearchGameVideo_Click(object sender, RoutedEventArgs e)
        {
            var game = dgGames.SelectedItem as GameInfo ?? _scannedGames.FirstOrDefault(g => g.IsSelected);
            if (game == null)
            {
                MessageBox.Show("请先选中或勾选一个游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string query = $"{game.Title} wii play";
            string url = "https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(query);
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("无法打开浏览器：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        private void MenuOpenGameLocation_Click(object sender, RoutedEventArgs e)
        {
            var game = dgGames.SelectedItem as GameInfo ?? _scannedGames.FirstOrDefault(g => g.IsSelected);
            if (game == null || string.IsNullOrEmpty(game.Path))
            {
                MessageBox.Show("请先选中或勾选一个游戏，且该游戏有路径。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string folder = Path.GetDirectoryName(game.Path);
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            {
                MessageBox.Show("游戏所在目录不存在。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try { Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show("无法打开文件夹：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }

        #endregion

        #region 封面与游戏详情相关方法

        private void LoadCoverPath()
        {
            var settings = SettingsManager.GetSettings();
            _coverPath = settings.CoverPath;
            if (txtCoverPath != null) txtCoverPath.Text = _coverPath;
        }

        private void LoadWiiUCoverPath()
        {
            var settings = SettingsManager.GetSettings();
            _wiiuCoverPath = settings.WiiUCoverPath ?? string.Empty;
            if (txtWiiUCoverPath != null) txtWiiUCoverPath.Text = _wiiuCoverPath;
        }

        private void LoadXboxCoverPath()
        {
            var settings = SettingsManager.GetSettings();
            _xboxCoverPath = settings.XboxCoverPath ?? string.Empty;
            if (txtXboxCoverPath != null) txtXboxCoverPath.Text = _xboxCoverPath;
        }

        private void LoadDisc1CoverPath()
        {
            var settings = SettingsManager.GetSettings();
            _disc1CoverPath = settings.Disc1CoverPath ?? string.Empty;
            if (txtDisc1CoverPath != null) txtDisc1CoverPath.Text = _disc1CoverPath;
        }

        private void LoadDisc2CoverPath()
        {
            var settings = SettingsManager.GetSettings();
            _disc2CoverPath = settings.Disc2CoverPath ?? string.Empty;
            if (txtDisc2CoverPath != null) txtDisc2CoverPath.Text = _disc2CoverPath;
        }

        /// <summary>更新右侧封面预览（Disc + 3D）。</summary>
        private void UpdateGameVisuals(GameInfo game)
        {
            if (imgDiscCover == null || img3DCover == null)
                return;

            if (game == null || string.IsNullOrEmpty(_coverPath) || string.IsNullOrEmpty(game.GameId))
            {
                imgDiscCover.Source = null;
                img3DCover.Source = null;
                return;
            }

            string id = game.GameId;
            // Disc 封面
            string discPath = TryResolveCoverPath(id, "disc");
            // 3D 封面
            string cover3dPath = TryResolveCoverPath(id, "3d");

            imgDiscCover.Source = LoadBitmapOrNull(discPath);
            img3DCover.Source = LoadBitmapOrNull(cover3dPath);
        }

        /// <summary>更新下方“游戏简介 + 游戏信息”区域。</summary>
        private void UpdateGameExtraInfo(GameInfo game)
        {
            if (txtSynopsis == null || txtGameInfo == null)
                return;

            if (game == null)
            {
                txtSynopsis.Text = string.Empty;
                txtGameInfo.Text = string.Empty;
                return;
            }

            // 简介：优先显示 wiitdb 中的 synopsis，没有则提示“暂无简介”
            if (!string.IsNullOrWhiteSpace(game.Synopsis))
                txtSynopsis.Text = game.Synopsis.Trim();
            else
                txtSynopsis.Text = "暂无简介。";

            // 组装游戏信息（类似 Wii 游戏查询里的详情 + synopsis）
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"游戏ID: {game.GameId}");
            if (!string.IsNullOrWhiteSpace(game.Title))
                sb.AppendLine($"游戏名称: {game.Title}");
            if (!string.IsNullOrWhiteSpace(game.ChineseTitle))
                sb.AppendLine($"中文名称: {game.ChineseTitle}");
            if (!string.IsNullOrWhiteSpace(game.Platform))
                sb.AppendLine($"平台: {game.Platform}");
            if (!string.IsNullOrWhiteSpace(game.PlatformType))
                sb.AppendLine($"平台类型: {game.PlatformType}");
            if (!string.IsNullOrWhiteSpace(game.Region))
                sb.AppendLine($"区域: {game.Region}");
            if (game.Players > 0)
                sb.AppendLine($"玩家数量: {game.Players}");
            if (!string.IsNullOrWhiteSpace(game.Publisher))
                sb.AppendLine($"发行商: {game.Publisher}");
            if (!string.IsNullOrWhiteSpace(game.Developer))
                sb.AppendLine($"开发商: {game.Developer}");
            if (game.Controllers != null && game.Controllers.Any())
                sb.AppendLine("控制器: " + string.Join(", ", game.Controllers));
            if (game.Genres != null && game.Genres.Any())
                sb.AppendLine("游戏类型: " + string.Join(", ", game.Genres));
            if (game.Languages != null && game.Languages.Any())
                sb.AppendLine("支持语言: " + string.Join(", ", game.Languages));

            txtGameInfo.Text = sb.ToString();
        }

        private static BitmapImage LoadBitmapOrNull(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private string TryResolveCoverPath(string gameId, string typeFolder)
        {
            return TryResolveCoverPath(gameId, typeFolder, _coverPath);
        }

        private string TryResolveCoverPath(string gameId, string typeFolder, string basePath)
        {
            if (string.IsNullOrEmpty(basePath) || string.IsNullOrEmpty(gameId))
                return null;

            string[] extensions = { ".png", ".jpg" };
            foreach (string ext in extensions)
            {
                string fileName = gameId + ext;
                string path = System.IO.Path.Combine(basePath, typeFolder.ToLowerInvariant(), fileName);
                if (File.Exists(path)) return path;
                string cap = char.ToUpperInvariant(typeFolder[0]) + typeFolder.Substring(1).ToLowerInvariant();
                path = System.IO.Path.Combine(basePath, cap, fileName);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        private static void CopyDirectoryRecursive(string sourceDir, string destDir)
        {
            if (!Directory.Exists(destDir))
                Directory.CreateDirectory(destDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                var fileName = Path.GetFileName(file);
                var destPath = Path.Combine(destDir, fileName);
                try
                {
                    File.Copy(file, destPath, overwrite: false);
                }
                catch
                {
                    // 忽略单个文件复制失败
                }
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                var dirName = Path.GetFileName(dir);
                var destSubDir = Path.Combine(destDir, dirName);
                try
                {
                    CopyDirectoryRecursive(dir, destSubDir);
                }
                catch
                {
                    // 忽略子目录复制失败
                }
            }
        }

        #region Windows 外壳拷贝（显示系统进度窗口）

        private const uint FO_COPY = 0x0002;
        private const ushort FOF_NOCONFIRMMKDIR = 0x0200;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

        /// <summary>使用 Windows 外壳拷贝，弹出系统进度窗口。源可为多个文件/文件夹，目标为文件夹。</summary>
        /// <returns>true 表示成功，false 表示失败或用户取消</returns>
        private static bool ShellCopyWithProgress(IList<string> sourcePaths, string destFolder, IntPtr hwnd = default(IntPtr))
        {
            if (sourcePaths == null || sourcePaths.Count == 0 || string.IsNullOrEmpty(destFolder))
                return false;
            destFolder = Path.GetFullPath(destFolder);
            if (!destFolder.EndsWith(Path.DirectorySeparatorChar.ToString()))
                destFolder += Path.DirectorySeparatorChar;
            // pFrom/pTo 要求双空终止：每项用 \0 分隔，末尾 \0\0
            string pFrom = string.Join("\0", sourcePaths.Where(p => !string.IsNullOrEmpty(p))) + "\0\0";
            string pTo = destFolder + "\0\0";
            var op = new SHFILEOPSTRUCT
            {
                hwnd = hwnd,
                wFunc = FO_COPY,
                pFrom = pFrom,
                pTo = pTo,
                fFlags = FOF_NOCONFIRMMKDIR,
                fAnyOperationsAborted = false,
                hNameMappings = IntPtr.Zero,
                lpszProgressTitle = null
            };
            int ret = SHFileOperation(ref op);
            return ret == 0 && !op.fAnyOperationsAborted;
        }

        #endregion

        #endregion

        #region 浏览按钮事件处理

        private void BtnBrowseGamePath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择游戏存储路径";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtGamePath.Text = folderBrowser.SelectedPath;
                }
            }
        }

        private void BtnBrowseDatabasePath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择数据库路径";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtDatabasePath.Text = folderBrowser.SelectedPath;
                }
            }
        }

        private void BtnBrowseCoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择封面存储路径";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtCoverPath.Text = folderBrowser.SelectedPath;
                    _coverPath = folderBrowser.SelectedPath;
                }
            }
        }

        private void BtnBrowseWiiUCoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择 Wii U 封面存储路径（不填则使用上方封面路径）";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtWiiUCoverPath.Text = folderBrowser.SelectedPath;
                    _wiiuCoverPath = folderBrowser.SelectedPath;
                }
            }
        }

        private void BtnBrowseXboxCoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择 Xbox 360 封面存储路径（不填则使用上方封面路径）";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtXboxCoverPath.Text = folderBrowser.SelectedPath;
                    _xboxCoverPath = folderBrowser.SelectedPath;
                }
            }
        }

        private void BtnBrowseDisc1CoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择磁盘1 封面存储路径";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtDisc1CoverPath.Text = folderBrowser.SelectedPath;
                    _disc1CoverPath = folderBrowser.SelectedPath;
                }
            }
        }

        private void BtnBrowseDisc2CoverPath_Click(object sender, RoutedEventArgs e)
        {
            using (var folderBrowser = new System.Windows.Forms.FolderBrowserDialog())
            {
                folderBrowser.Description = "选择磁盘2 封面存储路径";
                if (folderBrowser.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtDisc2CoverPath.Text = folderBrowser.SelectedPath;
                    _disc2CoverPath = folderBrowser.SelectedPath;
                }
            }
        }

        #endregion

        #region 设置相关方法

        private void LoadSettings()
        {
            try
            {
                var settings = SettingsManager.GetSettings();
                
                // 加载通用设置
                chkAutoUpdate.IsChecked = settings.AutoUpdate;
                chkEnableLogging.IsChecked = settings.EnableLogging;
                chkCheckDevices.IsChecked = settings.CheckDevices;
                
                // 加载路径设置
                txtGamePath.Text = settings.GamePath;
                txtDatabasePath.Text = settings.DatabasePath;
                txtCoverPath.Text = settings.CoverPath;
                _coverPath = settings.CoverPath;
                if (txtWiiUCoverPath != null) txtWiiUCoverPath.Text = settings.WiiUCoverPath ?? string.Empty;
                _wiiuCoverPath = settings.WiiUCoverPath ?? string.Empty;
                if (txtXboxCoverPath != null) txtXboxCoverPath.Text = settings.XboxCoverPath ?? string.Empty;
                _xboxCoverPath = settings.XboxCoverPath ?? string.Empty;
                if (txtDisc1CoverPath != null) txtDisc1CoverPath.Text = settings.Disc1CoverPath ?? string.Empty;
                _disc1CoverPath = settings.Disc1CoverPath ?? string.Empty;
                if (txtDisc2CoverPath != null) txtDisc2CoverPath.Text = settings.Disc2CoverPath ?? string.Empty;
                _disc2CoverPath = settings.Disc2CoverPath ?? string.Empty;

                // 加载网络设置
                txtApiKey.Text = settings.ApiKey;
                chkEnableProxy.IsChecked = settings.EnableProxy;

                // 加载封面下载设置
                if (chkCover2D != null) chkCover2D.IsChecked = settings.DownloadWiiCover2D;
                if (chkCover3D != null) chkCover3D.IsChecked = settings.DownloadWiiCover3D;
                if (chkCoverDisc != null) chkCoverDisc.IsChecked = settings.DownloadWiiDiscCover;
                if (chkCoverFull != null) chkCoverFull.IsChecked = settings.DownloadWiiFullCover;

                // 加载主题设置
                if (cboTheme != null)
                {
                    string themeName = settings.Theme ?? "Default";
                    for (int i = 0; i < cboTheme.Items.Count; i++)
                    {
                        if (cboTheme.Items[i] is ComboBoxItem cbi && string.Equals(cbi.Tag?.ToString(), themeName, StringComparison.OrdinalIgnoreCase))
                        {
                            cboTheme.SelectedIndex = i;
                            break;
                        }
                    }
                    // 应用保存的主题
                    App.SwitchTheme(themeName);
                }

                // 加载模拟器路径设置
                if (txtDolphinPath != null) txtDolphinPath.Text = settings.DolphinPath ?? string.Empty;
                if (txtSwitchPath != null) txtSwitchPath.Text = settings.SwitchEmulatorPath ?? string.Empty;
                if (txtPlayStationPath != null) txtPlayStationPath.Text = settings.PlayStationEmulatorPath ?? string.Empty;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"加载设置时出错: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnSaveSettings_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var current = SettingsManager.GetSettings();
                var settings = new AppSettings
                {
                    // 保存通用设置
                    AutoUpdate = chkAutoUpdate.IsChecked ?? false,
                    EnableLogging = chkEnableLogging.IsChecked ?? false,
                    CheckDevices = chkCheckDevices.IsChecked ?? false,
                    UseEnglish = current.UseEnglish,
                    Theme = (cboTheme?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "Default",

                    // Wii 封面下载设置
                    DownloadWiiCover2D = chkCover2D?.IsChecked ?? true,
                    DownloadWiiCover3D = chkCover3D?.IsChecked ?? true,
                    DownloadWiiDiscCover = chkCoverDisc?.IsChecked ?? true,
                    DownloadWiiFullCover = chkCoverFull?.IsChecked ?? true,

                    // 路径设置
                    GamePath = txtGamePath.Text,
                    DatabasePath = txtDatabasePath.Text,
                    CoverPath = txtCoverPath.Text,
                    WiiUCoverPath = txtWiiUCoverPath != null ? txtWiiUCoverPath.Text : string.Empty,
                    XboxCoverPath = txtXboxCoverPath != null ? txtXboxCoverPath.Text : string.Empty,
                    Disc1CoverPath = txtDisc1CoverPath != null ? txtDisc1CoverPath.Text : string.Empty,
                    Disc2CoverPath = txtDisc2CoverPath != null ? txtDisc2CoverPath.Text : string.Empty,
                    DolphinPath = txtDolphinPath?.Text ?? string.Empty,
                    SwitchEmulatorPath = txtSwitchPath?.Text ?? string.Empty,
                    PlayStationEmulatorPath = txtPlayStationPath?.Text ?? string.Empty,
                    LastScanPath = current.LastScanPath,
                    LastXboxScanPath = current.LastXboxScanPath,
                    LastPluginEditorPluginsDir = current.LastPluginEditorPluginsDir,
                    LastPluginEditorRomsDir = current.LastPluginEditorRomsDir,
                    LastPluginEditorImagesDir = current.LastPluginEditorImagesDir,
                    LastPluginEditorTitlesFile = current.LastPluginEditorTitlesFile,
                    LastCoverExportPath = current.LastCoverExportPath,

                    // 网络设置
                    ApiKey = txtApiKey.Text,
                    EnableProxy = chkEnableProxy.IsChecked ?? false,
                    LastUpdateCheckUtc = current.LastUpdateCheckUtc,
                    LatestReleaseCachedAtUtc = current.LatestReleaseCachedAtUtc,
                    CachedLatestVersion = current.CachedLatestVersion,
                    CachedLatestTagName = current.CachedLatestTagName,
                    CachedLatestName = current.CachedLatestName,
                    CachedLatestBody = current.CachedLatestBody,
                    CachedLatestPublishedAt = current.CachedLatestPublishedAt,
                    CachedLatestDownloadUrl = current.CachedLatestDownloadUrl,
                    CachedLatestDownloadSize = current.CachedLatestDownloadSize
                };

                SettingsManager.UpdateSettings(settings);
                
                _coverPath = settings.CoverPath;
                _wiiuCoverPath = settings.WiiUCoverPath ?? string.Empty;
                _xboxCoverPath = settings.XboxCoverPath ?? string.Empty;

                MessageBox.Show(AppLanguage.L("设置保存成功！", "Settings saved successfully!"), AppLanguage.L("成功", "Success"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"{(AppLanguage.IsEnglish ? "Error saving settings: " : "保存设置时出错: ")}{ex.Message}", AppLanguage.L("错误", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnLanguage_Click(object sender, RoutedEventArgs e)
        {
            var settings = SettingsManager.GetSettings();
            settings.UseEnglish = !settings.UseEnglish;
            SettingsManager.UpdateSettings(settings);
            ApplyLanguage();
            // 若插件编辑器已打开，同步刷新其语言
            if (_wiiPluginEditorWindow != null && _wiiPluginEditorWindow.IsLoaded)
            {
                try { _wiiPluginEditorWindow.ApplyLanguageFromGlobal(); } catch { }
            }
        }

        /// <summary>主题下拉框选择变更时立即切换主题</summary>
        private void CboTheme_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (cboTheme?.SelectedItem is ComboBoxItem item)
            {
                string themeName = item.Tag?.ToString() ?? "Default";
                App.SwitchTheme(themeName);
            }
        }

        // ==================== 模拟器路径浏览 ====================

        private void BtnBrowseDolphin_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "Dolphin 可执行文件|Dolphin.exe|所有文件|*.*",
                Title = "选择 Dolphin 模拟器路径"
            })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    txtDolphinPath.Text = dialog.FileName;
            }
        }

        private void BtnBrowseSwitch_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "Switch 模拟器可执行文件|*.exe|所有文件|*.*",
                Title = "选择 Nintendo Switch 模拟器路径"
            })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    txtSwitchPath.Text = dialog.FileName;
            }
        }

        private void BtnBrowsePlayStation_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "PS 模拟器可执行文件|*.exe|所有文件|*.*",
                Title = "选择 PlayStation 模拟器路径"
            })
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    txtPlayStationPath.Text = dialog.FileName;
            }
        }

        // ==================== 右键菜单 ====================

        /// <summary>右键菜单：使用 Dolphin 模拟器游玩选中游戏</summary>
        private void MenuItemPlayWithDolphin_Click(object sender, RoutedEventArgs e)
        {
            var settings = SettingsManager.GetSettings();
            string dolphinPath = settings.DolphinPath?.Trim();
            
            // 如果设置中没有配置或路径无效，尝试使用程序同目录的 Dolphin-x64
            if (string.IsNullOrEmpty(dolphinPath) || !File.Exists(dolphinPath))
            {
                string appDir = AppDomain.CurrentDomain.BaseDirectory;
                string defaultDolphinPath = Path.Combine(appDir, "Dolphin-x64", "Dolphin.exe");
                
                if (File.Exists(defaultDolphinPath))
                {
                    dolphinPath = defaultDolphinPath;
                    // 自动保存到设置
                    settings.DolphinPath = dolphinPath;
                    SettingsManager.UpdateSettings(settings);
                }
                else
                {
                    MessageBox.Show(
                        AppLanguage.L("请先在设置中配置 Dolphin 模拟器路径，或将 Dolphin-x64 文件夹放在程序同目录下！", "Please configure the Dolphin emulator path in settings first, or place Dolphin-x64 folder in the program directory!"),
                        AppLanguage.L("提示", "Tip"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            // 获取所有选中的游戏
            var selectedGames = dgGames.SelectedItems.Cast<GameInfo>().ToList();
            if (selectedGames.Count == 0)
            {
                MessageBox.Show(AppLanguage.L("请先选择要游玩的游戏！", "Please select a game first!"),
                    AppLanguage.L("提示", "Tip"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // 只启动第一个选中的游戏
            var game = selectedGames[0];
            if (string.IsNullOrEmpty(game.Path))
            {
                MessageBox.Show(AppLanguage.L("该游戏路径无效！", "Invalid game path!"),
                    AppLanguage.L("提示", "Tip"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                // Dolphin 支持直接传入游戏文件/文件夹路径启动
                var psi = new ProcessStartInfo
                {
                    FileName = dolphinPath,
                    Arguments = $"\"{game.Path}\"",
                    UseShellExecute = true
                };
                Process.Start(psi);
                MessageBox.Show(
                    AppLanguage.L($"正在使用 Dolphin 打开《{game.Title}》...", $"Launching {game.Title} with Dolphin..."),
                    AppLanguage.L("提示", "Tip"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(AppLanguage.L($"启动 Dolphin 失败：{ex.Message}", $"Failed to launch Dolphin: {ex.Message}"),
                    AppLanguage.L("错误", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>右键菜单：打开游戏所在目录</summary>
        private void MenuItemOpenGameFolder_Click(object sender, RoutedEventArgs e)
        {
            var selectedGames = dgGames.SelectedItems.Cast<GameInfo>().ToList();
            if (selectedGames.Count == 0) return;

            var game = selectedGames[0];
            if (string.IsNullOrEmpty(game.Path)) return;

            try
            {
                string dir = Directory.Exists(game.Path) ? game.Path : System.IO.Path.GetDirectoryName(game.Path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    Process.Start("explorer.exe", $"\"{dir}\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(AppLanguage.L($"打开目录失败：{ex.Message}", $"Failed to open folder: {ex.Message}"),
                    AppLanguage.L("错误", "Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>根据当前设置刷新主界面中/英文案</summary>
        private void ApplyLanguage()
        {
            bool en = AppLanguage.IsEnglish;
            string L(string zh, string enStr) => en ? enStr : zh;

            // 标题栏
            if (txtHeaderSubtitle != null) txtHeaderSubtitle.Text = L("多合一游戏管理工具 | by：B站:86年复古游戏厅", "All-in-one game manager | by: Bilibili 86复古游戏厅");
            if (btnCheckUpdate != null) btnCheckUpdate.Content = L("检查更新", "Check Update");
            if (btnLanguage != null) btnLanguage.Content = en ? "中文" : "English";

            // 标签页
            if (tabSettings != null) tabSettings.Header = L("设置", "Settings");
            if (tabWii != null) tabWii.Header = "Wii / NGC";
            if (tabWiiU != null) tabWiiU.Header = "Wii U";
            if (tabXbox != null) tabXbox.Header = "Xbox 360";

            // 设置页
            if (txtSettingsTitle != null) txtSettingsTitle.Text = L("设置", "Settings");
            if (expGeneral != null) expGeneral.Header = L("通用设置", "General");
            if (expPath != null) expPath.Header = L("路径设置", "Paths");
            if (expNetwork != null) expNetwork.Header = L("网络设置", "Network");
            if (chkAutoUpdate != null) chkAutoUpdate.Content = L("启用自动更新", "Enable auto-update");
            if (chkEnableLogging != null) chkEnableLogging.Content = L("启用日志记录", "Enable logging");
            if (chkCheckDevices != null) chkCheckDevices.Content = L("启动时检查设备", "Check devices on startup");
            if (lblGamePath != null) lblGamePath.Text = L("游戏存储路径:", "Game path:");
            if (lblDatabasePath != null) lblDatabasePath.Text = L("数据库路径:", "Database path:");
            if (lblCoverPath != null) lblCoverPath.Text = L("封面存储路径:", "Cover path:");
            if (lblWiiUCoverPath != null) lblWiiUCoverPath.Text = L("Wii U 封面路径:", "Wii U cover path:");
            if (lblXboxCoverPath != null) lblXboxCoverPath.Text = L("Xbox 360 封面路径:", "Xbox 360 cover path:");
            if (lblDisc1CoverPath != null) lblDisc1CoverPath.Text = L("磁盘1封面路径:", "Disc 1 cover path:");
            if (lblDisc2CoverPath != null) lblDisc2CoverPath.Text = L("磁盘2封面路径:", "Disc 2 cover path:");
            if (btnBrowseGamePath != null) btnBrowseGamePath.Content = L("浏览...", "Browse...");
            if (btnBrowseDatabasePath != null) btnBrowseDatabasePath.Content = L("浏览...", "Browse...");
            if (btnBrowseCoverPath != null) btnBrowseCoverPath.Content = L("浏览...", "Browse...");
            if (btnBrowseWiiUCoverPath != null) btnBrowseWiiUCoverPath.Content = L("浏览...", "Browse...");
            if (btnBrowseXboxCoverPath != null) btnBrowseXboxCoverPath.Content = L("浏览...", "Browse...");
            if (btnBrowseDisc1CoverPath != null) btnBrowseDisc1CoverPath.Content = L("浏览...", "Browse...");
            if (btnBrowseDisc2CoverPath != null) btnBrowseDisc2CoverPath.Content = L("浏览...", "Browse...");
            if (lblApiKey != null) lblApiKey.Text = L("元数据API密钥:", "Metadata API key:");
            if (chkEnableProxy != null) chkEnableProxy.Content = L("启用代理", "Enable proxy");
            if (expCoverDownload != null) expCoverDownload.Header = L("封面下载设置", "Cover download options");
            if (chkCover2D != null) chkCover2D.Content = L("2D 封面", "2D cover");
            if (chkCover3D != null) chkCover3D.Content = L("3D 封面", "3D cover");
            if (chkCoverDisc != null) chkCoverDisc.Content = L("Disc 封面", "Disc cover");
            if (chkCoverFull != null) chkCoverFull.Content = L("Full 封面", "Full cover");
            if (btnSaveSettings != null) btnSaveSettings.Content = L("保存设置", "Save settings");

            // WII 页
            if (txtWiiSectionTitle != null) txtWiiSectionTitle.Text = L("Wii / NGC 游戏管理", "Wii / NGC Games");
            if (btnListSourceDirectory != null) btnListSourceDirectory.Content = L("目录", "Directory");
            if (btnListSourceDisk1 != null) btnListSourceDisk1.Content = L("磁盘1", "Disk 1");
            if (btnListSourceDisk2 != null) btnListSourceDisk2.Content = L("磁盘2", "Disk 2");
            if (btnDisc1CoverPath != null) btnDisc1CoverPath.Content = L("磁盘1封面", "Disc 1 Cover");
            if (btnDisc2CoverPath != null) btnDisc2CoverPath.Content = L("磁盘2封面", "Disc 2 Cover");
            if (btnGameQuery != null) btnGameQuery.Content = L("数据库", "Database");
            if (btnAddSource != null) btnAddSource.Content = L("添加", "Add");
            if (btnSelectMissingOnDisk != null) btnSelectMissingOnDisk.Content = L("选择", "Select");
            if (btnRemoveSelected != null) btnRemoveSelected.Content = L("删除", "Remove");
            if (btnCopyToDisk != null) btnCopyToDisk.Content = L("拷贝", "Copy");
            if (btnWiiDownloadCovers != null) btnWiiDownloadCovers.Content = L("封面", "Covers");
            if (btnWiiList != null) btnWiiList.Content = L("列表", "List");
            if (btnRenameGames != null) btnRenameGames.Content = L("重命名", "Rename");
            if (btnWiiPluginEditor != null) btnWiiPluginEditor.Content = L("WiiFlow 插件", "WiiFlow");
            if (btnEmulationWii != null) btnEmulationWii.Content = L("复古系统", "Emulation Wii");
            if (gbDiscCoverWii != null) gbDiscCoverWii.Header = L("Disc 封面", "Disc cover");
            if (gb3DCoverWii != null) gb3DCoverWii.Header = L("3D 封面", "3D cover");
            if (lblAdvancedWii != null) lblAdvancedWii.Text = L("高级筛选", "Filters");
            if (lblDetailsWii != null) lblDetailsWii.Text = L("游戏详情", "Game details");
            if (lblInfoWii != null) lblInfoWii.Text = L("信息", "Information");
            if (lblSynopsisWii != null) lblSynopsisWii.Text = L("简介", "Synopsis");
            if (lblSearchWii != null) lblSearchWii.Text = L("搜索", "Search");
            if (btnWiiSearch != null) btnWiiSearch.Content = L("搜索", "Search");
            if (btnWiiClearSearch != null) btnWiiClearSearch.Content = L("清除", "Clear");
            if (btnWiiFilterReset != null) btnWiiFilterReset.Content = L("重置筛选", "Reset");
            if (lblEmptyWii != null) lblEmptyWii.Text = L("游戏库还是空的", "Your library is empty");
            if (lblEmptyHintWii != null) lblEmptyHintWii.Text = L("点击「添加」开始管理游戏", "Choose Add to import games");
            ApplyLanguageDataGridWii();

            // WIIU 页
            if (txtWiiUSectionTitle != null) txtWiiUSectionTitle.Text = L("Wii U 游戏管理", "Wii U Games");
            if (btnWiiUGameQuery != null) btnWiiUGameQuery.Content = L("数据库", "Database");
            if (btnWiiUAddSource != null) btnWiiUAddSource.Content = L("添加", "Add");
            if (btnWiiUSelect != null) btnWiiUSelect.Content = L("选择", "Select");
            if (btnWiiURemoveSelected != null) btnWiiURemoveSelected.Content = L("删除", "Remove");
            if (btnWiiUCopy != null) btnWiiUCopy.Content = L("拷贝", "Copy");
            if (btnWiiUList != null) btnWiiUList.Content = L("列表", "List");
            if (btnWiiUDownloadCovers != null) btnWiiUDownloadCovers.Content = L("封面", "Covers");
            if (gbDiscCoverWiiU != null) gbDiscCoverWiiU.Header = L("Disc 封面", "Disc cover");
            if (gb3DCoverWiiU != null) gb3DCoverWiiU.Header = L("3D 封面", "3D cover");
            if (lblAdvancedWiiU != null) lblAdvancedWiiU.Text = L("高级筛选", "Filters");
            if (lblDetailsWiiU != null) lblDetailsWiiU.Text = L("游戏详情", "Game details");
            if (lblInfoWiiU != null) lblInfoWiiU.Text = L("信息", "Information");
            if (lblSynopsisWiiU != null) lblSynopsisWiiU.Text = L("简介", "Synopsis");
            if (lblSearchWiiU != null) lblSearchWiiU.Text = L("搜索", "Search");
            if (btnWiiUSearch != null) btnWiiUSearch.Content = L("搜索", "Search");
            if (btnWiiUClearSearch != null) btnWiiUClearSearch.Content = L("清除", "Clear");
            if (btnWiiUFilterReset != null) btnWiiUFilterReset.Content = L("重置筛选", "Reset");
            if (lblEmptyWiiU != null) lblEmptyWiiU.Text = L("游戏库还是空的", "Your library is empty");
            if (lblEmptyHintWiiU != null) lblEmptyHintWiiU.Text = L("点击「添加」开始管理游戏", "Choose Add to import games");
            ApplyLanguageDataGridWiiU();

            // XBOX 页
            if (txtXboxSectionTitle != null) txtXboxSectionTitle.Text = L("Xbox 360 游戏管理", "Xbox 360 Games");
            if (btnXboxGameQuery != null) btnXboxGameQuery.Content = L("数据库", "Database");
            if (btnXboxAddSource != null) btnXboxAddSource.Content = L("添加", "Add");
            if (btnXboxSelect != null) btnXboxSelect.Content = L("选择", "Select");
            if (btnXboxRemoveSelected != null) btnXboxRemoveSelected.Content = L("删除", "Remove");
            if (btnXboxCopy != null) btnXboxCopy.Content = L("拷贝", "Copy");
            if (btnXboxDownloadCover != null) btnXboxDownloadCover.Content = L("封面", "Covers");
            if (btnXboxAddToDb != null) btnXboxAddToDb.Content = L("加入数据库", "Add to DB");
            if (btnXboxList != null) btnXboxList.Content = L("列表", "List");
            if (gbCoverXbox != null) gbCoverXbox.Header = L("封面", "Cover");
            if (gbStatusXbox != null) gbStatusXbox.Header = L("状态", "Status");
            if (txtXboxStatus != null) txtXboxStatus.Text = L("选中游戏显示详情", "Select a game to see details");
            if (lblAdvancedXbox != null) lblAdvancedXbox.Text = L("高级筛选", "Filters");
            if (lblDetailsXbox != null) lblDetailsXbox.Text = L("游戏详情", "Game details");
            if (lblInfoXbox != null) lblInfoXbox.Text = L("信息", "Information");
            if (lblSynopsisXbox != null) lblSynopsisXbox.Text = L("简介", "Synopsis");
            if (lblSearchXbox != null) lblSearchXbox.Text = L("搜索", "Search");
            if (btnXboxSearch != null) btnXboxSearch.Content = L("搜索", "Search");
            if (btnXboxClearSearch != null) btnXboxClearSearch.Content = L("清除", "Clear");
            if (btnXboxFilterReset != null) btnXboxFilterReset.Content = L("重置筛选", "Reset");
            if (lblEmptyXbox != null) lblEmptyXbox.Text = L("游戏库还是空的", "Your library is empty");
            if (lblEmptyHintXbox != null) lblEmptyHintXbox.Text = L("点击「添加」开始管理游戏", "Choose Add to import games");
            ApplyLanguageDataGridXbox();
        }

        private void ApplyLanguageDataGridWii()
        {
            if (dgGames?.Columns == null || dgGames.Columns.Count < 7) return;
            Func<string, string, string> L = AppLanguage.L;
            dgGames.Columns[0].Header = L("选", "Sel");
            dgGames.Columns[1].Header = L("游戏ID", "Game ID");
            dgGames.Columns[2].Header = L("游戏名称", "Title");
            dgGames.Columns[3].Header = L("中文名称", "Chinese title");
            dgGames.Columns[4].Header = L("大小", "Size");
            dgGames.Columns[5].Header = L("平台", "Platform");
            dgGames.Columns[6].Header = L("格式", "Format");
        }

        private void ApplyLanguageDataGridWiiU()
        {
            if (dgGamesWiiU?.Columns == null || dgGamesWiiU.Columns.Count < 6) return;
            Func<string, string, string> L = AppLanguage.L;
            dgGamesWiiU.Columns[0].Header = L("选", "Sel");
            dgGamesWiiU.Columns[1].Header = "TITLEID";
            dgGamesWiiU.Columns[2].Header = L("游戏名称", "Title");
            dgGamesWiiU.Columns[3].Header = L("中文名称", "Chinese title");
            dgGamesWiiU.Columns[4].Header = L("大小", "Size");
            dgGamesWiiU.Columns[5].Header = L("文件夹", "Folder");
        }

        private void ApplyLanguageDataGridXbox()
        {
            if (dgGamesXbox?.Columns == null || dgGamesXbox.Columns.Count < 6) return;
            Func<string, string, string> L = AppLanguage.L;
            dgGamesXbox.Columns[0].Header = L("选", "Sel");
            dgGamesXbox.Columns[1].Header = L("游戏ID", "Game ID");
            dgGamesXbox.Columns[2].Header = L("游戏名称", "Title");
            dgGamesXbox.Columns[3].Header = L("中文名称", "Chinese title");
            dgGamesXbox.Columns[4].Header = L("大小", "Size");
            dgGamesXbox.Columns[5].Header = L("格式", "Format");
        }

        #endregion

        #region 游戏查询窗口

        private void BtnGameQuery_Click(object sender, RoutedEventArgs e)
        {
            var queryWindow = new WiiGameQueryWindow(_coverPath)
            {
                Owner = this
            };
            ShowMainWindowToTray("U-Wii-X Fusion（Wii 游戏查询中）");
            try
            {
                queryWindow.ShowDialog();
            }
            finally
            {
                RestoreMainWindowFromTray();
            }
        }

        #endregion

        #region 图片预览

        private void CoverImage_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is Image image && image.Source is BitmapImage bitmapImage)
            {
                var previewWindow = new ImagePreviewWindow
                {
                    Owner = this
                };
                previewWindow.SetImageSource(bitmapImage);
                previewWindow.Show();
                e.Handled = true;
            }
        }

        #endregion
    }
}
