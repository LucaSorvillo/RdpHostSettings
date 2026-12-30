using Microsoft.UI.Xaml.Controls;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

public sealed partial class AboutPage : UserControl
{
    public AboutPage(AboutViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public AboutViewModel ViewModel { get; }
}
