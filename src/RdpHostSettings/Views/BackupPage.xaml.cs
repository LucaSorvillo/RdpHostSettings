using Microsoft.UI.Xaml.Controls;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

public sealed partial class BackupPage : UserControl
{
    public BackupPage(BackupViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public BackupViewModel ViewModel { get; }

    public static InfoBarSeverity NoticeSeverity(bool isError) => isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    public static bool HasText(string text) => text.Length > 0;
}
