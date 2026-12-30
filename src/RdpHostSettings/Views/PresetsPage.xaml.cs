using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

public sealed partial class PresetsPage : UserControl
{
    public PresetsPage(PresetsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PresetsViewModel.SelectedCard))
            {
                ShowSelectedCard();
            }
        };
    }

    public PresetsViewModel ViewModel { get; }

    private void OnCardsLoaded(object sender, RoutedEventArgs e) => ShowSelectedCard();

    private void ShowSelectedCard()
    {
        if (CardsView.SelectedItem != ViewModel.SelectedCard)
        {
            CardsView.Select(ViewModel.Cards.ToList().IndexOf(ViewModel.SelectedCard));
        }
    }

    private void OnCardSelected(ItemsView sender, ItemsViewSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem is PresetCard card && card != ViewModel.SelectedCard)
        {
            ViewModel.Choose(card);
        }
    }
}
