using System;
using System.Threading;
using System.Windows;

namespace U_Wii_X_Fusion
{
    public partial class ProgressDialog : Window
    {
        private CancellationTokenSource _cts = new CancellationTokenSource();
        private int _current = 0;
        private int _total = 0;
        public Action OnLoaded { get; set; }

        public ProgressDialog()
        {
            InitializeComponent();
            Loaded += ProgressDialog_Loaded;
        }

        private void ProgressDialog_Loaded(object sender, RoutedEventArgs e)
        {
            OnLoaded?.Invoke();
        }

        public CancellationToken CancellationToken => _cts.Token;

        public void SetTotal(int total)
        {
            _total = total;
            _current = 0;
            if (Dispatcher.CheckAccess())
            {
                UpdateProgress();
            }
            else
            {
                Dispatcher.Invoke(() => UpdateProgress());
            }
        }

        public void IncrementProgress(string status = null)
        {
            _current++;
            if (Dispatcher.CheckAccess())
            {
                if (!string.IsNullOrEmpty(status))
                {
                    txtStatus.Text = status;
                }
                UpdateProgress();
            }
            else
            {
                Dispatcher.Invoke(() =>
                {
                    if (!string.IsNullOrEmpty(status))
                    {
                        txtStatus.Text = status;
                    }
                    UpdateProgress();
                });
            }
        }

        public void SetProgress(int current, int total, string status = null)
        {
            _current = current;
            _total = total;
            if (Dispatcher.CheckAccess())
            {
                if (!string.IsNullOrEmpty(status))
                {
                    txtStatus.Text = status;
                }
                UpdateProgress();
            }
            else
            {
                Dispatcher.Invoke(() =>
                {
                    if (!string.IsNullOrEmpty(status))
                    {
                        txtStatus.Text = status;
                    }
                    UpdateProgress();
                });
            }
        }

        public void SetStatus(string status)
        {
            if (Dispatcher.CheckAccess())
            {
                txtStatus.Text = status;
            }
            else
            {
                Dispatcher.Invoke(() => txtStatus.Text = status);
            }
        }

        private void UpdateProgress()
        {
            if (_total > 0)
            {
                progressBar.Value = (double)_current / _total * 100;
                txtProgress.Text = $"{_current} / {_total}";
            }
            else
            {
                progressBar.Value = 0;
                txtProgress.Text = "0 / 0";
            }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            _cts.Cancel();
            btnCancel.IsEnabled = false;
            btnCancel.Content = "取消中...";
        }

        private bool _completed;
        public void Complete()
        {
            _completed = true;
            Close();
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (!_completed && OnLoaded != null)
            {
                e.Cancel = true;
                _cts.Cancel();
                btnCancel.IsEnabled = false;
            }
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _cts?.Dispose();
            base.OnClosed(e);
        }
    }
}