using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using RdpHostSettings.Core.Policies;
using RdpHostSettings.ViewModels;

namespace RdpHostSettings.Views;

public sealed partial class PoliciesPage : UserControl
{
    public PoliciesPage(PoliciesViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public PoliciesViewModel ViewModel { get; }

    public static string CopyName(string title) => $"{AppHost.Current.Text["Common_Copy"]}: {title}";

    /// <summary>Apre un criterio, lo porta in vista e ci sposta lo stato attivo della tastiera.</summary>
    public async Task RevealAsync(PolicyDefinition policy)
    {
        var index = ViewModel.Reveal(policy);
        UpdateLayout();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            // L'elenco crea solo gli elementi visibili e stima la posizione degli altri: la stima si corregge
            // dopo ogni spostamento, quindi si ripete finché il criterio non è davvero in cima.
            var element = PolicyList.GetOrCreateElement(index);
            UpdateLayout();
            element.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0, AnimationDesired = false });
            if (attempt == 0)
            {
                (FocusManager.FindFirstFocusableElement(element) as Control)?.Focus(FocusState.Keyboard);
            }

            await Task.Delay(60);
        }
    }
}

public sealed partial class PolicyItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Group { get; set; }

    public DataTemplate? Policy { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item is PolicyGroupHeader ? Group : Policy;

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}

public sealed partial class PolicyRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Info { get; set; }

    public DataTemplate? Choice { get; set; }

    public DataTemplate? Number { get; set; }

    public DataTemplate? Text { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        ChoiceRow => Choice,
        NumberRow => Number,
        TextRow => Text,
        _ => Info,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
