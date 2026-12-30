using CommunityToolkit.WinUI.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using RdpHostSettings.Core.Model;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

public sealed partial class RegistryPage : UserControl
{
    public RegistryPage(RegistryViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public RegistryViewModel ViewModel { get; }

    /// <summary>Porta in vista un valore trovato con la ricerca e ci sposta lo stato attivo della tastiera.</summary>
    public void Reveal(ValueId id)
    {
        UpdateLayout();
        if (FindCard(GroupList, id.Name) is { } card)
        {
            card.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3, AnimationDesired = false });
            (FocusManager.FindFirstFocusableElement(card) as Control)?.Focus(FocusState.Keyboard);
        }
    }

    private static SettingsCard? FindCard(DependencyObject parent, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            var found = child is SettingsCard { Header: string header } card && header == name ? card : FindCard(child, name);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }
}
