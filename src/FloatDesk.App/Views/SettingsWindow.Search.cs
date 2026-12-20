using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace FloatDesk.App.Views;

public partial class SettingsWindow
{
    private sealed record SearchPage(string Label, string Keywords, (TabControl Tabs, TabItem Item)[] Route);
    private SearchPage[]? _searchPages;

    private void OnSettingsSearchChanged(object sender, TextChangedEventArgs e) => RefreshSearch();
    private void OnSettingsSearchFocused(object sender, KeyboardFocusChangedEventArgs e) => RefreshSearch();

    private void RefreshSearch()
    {
        if (SettingsSearchPopup is null || SettingsSearchResults is null || SettingsSearchEmpty is null ||
            SettingsSearchBox is null || !IsLoaded) return;
        var query = SettingsSearchBox.Text.Trim();
        if (query.Length == 0)
        {
            SettingsSearchPopup.IsOpen = false;
            return;
        }

        _searchPages ??= IndexTabs(SettingsTabControl, []).ToArray();
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matches = _searchPages.Where(page => terms.All(term =>
                page.Label.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                page.Keywords.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(page => page.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ThenBy(page => page.Route.Length)
            .Take(12).ToArray();
        SettingsSearchResults.ItemsSource = matches;
        SettingsSearchResults.SelectedIndex = matches.Length == 0 ? -1 : 0;
        SettingsSearchEmpty.Visibility = matches.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        SettingsSearchPopup.IsOpen = true;
    }

    private IEnumerable<SearchPage> IndexTabs(TabControl tabs, (TabControl Tabs, TabItem Item)[] parent)
    {
        foreach (var item in tabs.Items.OfType<TabItem>())
        {
            var route = parent.Append((Tabs: tabs, Item: item)).ToArray();
            var label = string.Join(" / ", route.Select(step => AutomationProperties.GetName(step.Item) is { Length: > 0 } name
                ? name : step.Item.Header as string).Where(name => !string.IsNullOrWhiteSpace(name)));
            if (item.Content is not DependencyObject body) continue;
            var parts = SearchContent(body).ToArray();
            var keywords = parts.SelectMany(part => new[]
            {
                AutomationProperties.GetName(part),
                part == UiStyleComboBox ? "终末地 云月玻璃" : null,
                part switch
                {
                    TextBlock text when !BindingOperations.IsDataBound(text, TextBlock.TextProperty) => text.Text,
                    ContentControl { Content: string text } => text,
                    HeaderedContentControl { Header: string text } => text,
                    _ => null
                }
            }).Where(text => !string.IsNullOrWhiteSpace(text));
            yield return new SearchPage(label, string.Join(' ', keywords), route);
            foreach (var nested in parts.OfType<TabControl>())
                foreach (var match in IndexTabs(nested, route))
                    yield return match;
        }
    }

    private static IEnumerable<DependencyObject> SearchContent(DependencyObject element)
    {
        yield return element;
        if (element is TabControl) yield break;
        foreach (var child in LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>())
            foreach (var part in SearchContent(child))
                yield return part;
    }

    private void OnSettingsSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (!SettingsSearchPopup.IsOpen) return;
        switch (e.Key)
        {
            case Key.Escape:
                SettingsSearchPopup.IsOpen = false;
                break;
            case Key.Enter when SettingsSearchResults.SelectedItem is SearchPage page:
                NavigateToSearchPage(page);
                break;
            case Key.Up or Key.Down when SettingsSearchResults.Items.Count > 0:
                var direction = e.Key == Key.Down ? 1 : -1;
                SettingsSearchResults.SelectedIndex = Math.Clamp(
                    SettingsSearchResults.SelectedIndex + direction, 0, SettingsSearchResults.Items.Count - 1);
                SettingsSearchResults.ScrollIntoView(SettingsSearchResults.SelectedItem);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void OnSettingsSearchResultClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject element &&
            ItemsControl.ContainerFromElement(SettingsSearchResults, element) is ListBoxItem { Content: SearchPage page })
        {
            NavigateToSearchPage(page);
            e.Handled = true;
        }
    }

    private void NavigateToSearchPage(SearchPage page)
    {
        SettingsSearchBox.Focus();
        SettingsSearchBox.Clear();
        SettingsSearchPopup.IsOpen = false;
        foreach (var (tabs, item) in page.Route) tabs.SelectedItem = item;
    }
}
