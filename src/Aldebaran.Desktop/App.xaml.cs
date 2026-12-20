using Microsoft.UI.Xaml;

namespace Aldebaran.Desktop
{
    public partial class App : Application
    {
        private Window? window; public App()
        {
            this.InitializeComponent();
        }

        protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
        {
            window = new Views.MainWindow();
            window.Activate();
        }
    }
}

