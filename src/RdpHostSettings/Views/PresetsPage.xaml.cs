using CommunityToolkit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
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
        Loaded += (_, _) => FocusManager.LosingFocus += OnFocusMoving;
        Unloaded += (_, _) => FocusManager.LosingFocus -= OnFocusMoving;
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

    /// <summary>
    /// Chi entra nelle schede con Tab arriva su quella scelta. Non è solo comodità: se la scheda è stata scelta dal codice,
    /// in WinUI 2.7.2 ItemsView manda in errore l'app quando decide da sé dove mettere il focus.
    /// </summary>
    private void OnFocusMoving(object? sender, LosingFocusEventArgs args)
    {
        // Senza direzione il focus è già destinato a una scheda precisa: succede con un clic, o con la chiamata qui sotto.
        if (args.Direction == FocusNavigationDirection.None ||
            args.OldFocusedElement is ItemContainer ||
            args.NewFocusedElement is not ItemContainer ||
            !args.TryCancel())
        {
            return;
        }

        var state = args.FocusState;
        DispatcherQueue.TryEnqueue(() => CardsView.FindDescendant<ItemContainer>(card => card.IsSelected)?.Focus(state));
    }

    private void OnCardSelected(ItemsView sender, ItemsViewSelectionChangedEventArgs args)
    {
        if (sender.SelectedItem is PresetCard card && card != ViewModel.SelectedCard)
        {
            ViewModel.Choose(card);
        }
    }
}
