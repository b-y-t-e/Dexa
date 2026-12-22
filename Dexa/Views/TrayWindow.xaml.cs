using System;
using System.Windows;
using System.Windows.Input;
using Dexa.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Dexa.Views
{
    public partial class TrayWindow : BaseWindow
    {
        public TrayWindow()
        {
            InitializeComponent();
            IsVisibleChanged += (_, _) => (DataContext as TrayWindowViewModel)?.SetLiveRefresh(IsVisible);
        }

        private void Window_Deactivated(object sender, EventArgs e)
        {
            Hide();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        // Okno stoi nad paskiem zadań: gdy zawartość rośnie (np. pojawia się telefon), rośnie w górę.
        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            if (sizeInfo.HeightChanged && sizeInfo.PreviousSize.Height > 0)
                Top += sizeInfo.PreviousSize.Height - sizeInfo.NewSize.Height;
        }
    }
}
