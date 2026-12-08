using ExtraDry.Blazor.Components.Internal;
using ExtraDry.Core.Formatters;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using System.Diagnostics.CodeAnalysis;

namespace ExtraDry.Blazor;

public partial class DryTable<TItem> : ComponentBase, IDisposable, IExtraDryComponent
{
    /// <inheritdoc />
    [Parameter]
    public string CssClass { get; set; } = "";

    [Parameter, EditorRequired]
    public required object Decorator { get; set; }

    [Parameter]
    public ICollection<TItem>? Items { get; set; }

    [Parameter]
    public IListClient<TItem>? ItemsClient { get; set; }

    [Parameter]
    public Func<TItem, TItem>? GroupFunc { get; set; }

    [Parameter]
    public string? GroupColumn { get; set; }

    /// <summary>
    /// Indicates if command buttons should be shown for each row.  Commands must be contextual
    /// commands to appear on each row.  That is, they take a single item as a parameter.
    /// </summary>
    [Parameter]
    public bool ShowCommands { get; set; } = true;

    /// <summary>
    /// Indicates if the selection checkbox should be shown for this row.  If false, selection
    /// will still work by clicking the row, but no checkbox will be rendered.
    /// </summary>
    [Parameter]
    public bool ShowSelection { get; set; } = true;

    private QueryBuilderAccessor? QueryBuilderAccessor { get; set; }

    /// <inheritdoc />
    [Parameter(CaptureUnmatchedValues = true)]
    public Dictionary<string, object>? UnmatchedAttributes { get; set; }

    private DecoratorInfo decorator = null!; // Set in OnInitialized

    [Inject]
    private ILogger<DryTable<TItem>> Logger { get; set; } = null!;

    /// <summary>
    /// The total number of items in the list.  If -1, the total is unknown.
    /// </summary>
    public int Total { get; set; } = -1;

    /// <summary>
    /// Every table gets a unique identifier to allow multiple tables on one page, each with custom styles for that table only.
    /// </summary>
    private string TableId { get; init; } = $"DryTable{TableCount++}";

    private static int TableCount { get; set; }

    private string CustomStyle {
        get {
            var widths = string.Join(" ", decorator.TableProperties.Select(e => e.ColumnWidth));
            var check = DisplaySelection ? "48px " : "";
            var commands = HasCommandsColumn ? " 10fr" : "";
            var styles = $@"
            #{TableId} dry-tr {{
                grid-template-columns: {check}{widths}{commands};
            }}
            ";
            return styles;
        }
    }

    private bool HasCheckboxColumn => decorator.ListSelectMode == ListSelectMode.Multiple;

    private bool HasRadioColumn => decorator.ListSelectMode == ListSelectMode.Single;

    private bool HasCommandsColumn => decorator.ContextCommands.Any();

    private string CssClasses => DataConverter.JoinNonEmpty(" ", "sortable", ModelClass, FilteredClass, StateClass, CssClass);

    private string ModelClass => decorator.ModelType?.Name?.ToLowerInvariant() ?? "";

    private string FilteredClass => string.IsNullOrWhiteSpace(QueryBuilderAccessor?.QueryBuilder.Build().Filter) ? "unfiltered" : "filtered";

    private bool DisplaySelection => ShowSelection && (HasCheckboxColumn || HasRadioColumn);

    private string StateClass => (ProjectionListClient?.IsEmpty, ProjectionListClient?.IsLoading) switch {
        (null, _) => "loading",
        (false, _) => "full",
        (true, _) => "empty",
    };

    private Virtualize<ListItemInfo<TItem>>? VirtualContainer { get; set; }

    private SelectionSetAccessor? SelectionAccessor { get; set; }

    private int ColumnCount => decorator.TableProperties.Count +
        ((HasCheckboxColumn || HasRadioColumn) ? 1 : 0) +
        (HasCommandsColumn ? 1 : 0);

    protected override void OnInitialized()
    {
        Decorator ??= this;
        decorator = new DecoratorInfo(typeof(TItem), Decorator);
    }

    protected override void OnParametersSet()
    {
        if(SelectionAccessor is null) {
            SelectionAccessor = new SelectionSetAccessor(Decorator);
            SelectionAccessor.SelectionSet.MultipleSelect = decorator.ListSelectMode == ListSelectMode.Multiple;
            SelectionAccessor.SelectionSet.Changed += Selection_Changed;
        }
        if(QueryBuilderAccessor is null) {
            QueryBuilderAccessor = new QueryBuilderAccessor(Decorator);
            QueryBuilderAccessor.QueryBuilder.OnChanged += Query_Changed;
        }
        if(ItemsClient is not null) {
            if(!ReferenceEquals(ItemsClient, lastBoundItemsClient)) {
                lastBoundItemsClient = ItemsClient;
                lastBoundItems = null;
                LocalListClient = ItemsClient;
                RebuildClientChain();
            }
        }
        else if(Items is not null) {
            if(!ReferenceEquals(Items, lastBoundItems)) {
                lastBoundItems = Items;
                lastBoundItemsClient = null;
                LocalListClient = new InMemoryListClient<TItem>([.. Items]);
                RebuildClientChain();
            }
        }
        else if(LocalListClient is null) {
            throw new InvalidOperationException($"Either Items or ItemsClient must be provided for {typeof(TItem).Name}");
        }
    }

    /// <summary>
    /// Rebuilds the caching and projection clients whenever the bound `Items`/`ItemsClient`
    /// reference changes, so the table reflects the new data instead of the first snapshot ever
    /// bound to it.
    /// </summary>
    private void RebuildClientChain()
    {
        CachingItemsListClient = new CachingListClient<TItem>(LocalListClient!);
        ProjectionListClient = new ProjectionListClient<TItem, ListItemInfo<TItem>>(CachingItemsListClient,
                e => new ListItemInfo<TItem> { Item = e, IsLoaded = true });
        if(VirtualContainer != null) {
            _ = VirtualContainer.RefreshDataAsync();
        }
    }

    // ItemsClient - optionally passed by user.
    // LocalListClient - either memory list client around items, or ItemsClient
    // CachingItemsListClient - caching wrapper around LocalListClient
    // ProjectionListClient - wrapper around CachingItemsListClient to project TItem to ListItemInfo<TItem>

    private ICollection<TItem>? lastBoundItems;

    private IListClient<TItem>? lastBoundItemsClient;

    private IListClient<TItem>? LocalListClient { get; set; }

    private CachingListClient<TItem>? CachingItemsListClient { get; set; }

    [SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "Enforce that there are many options.")]
    private ProjectionListClient<TItem, ListItemInfo<TItem>>? ProjectionListClient { get; set; }

    private void Selection_Changed(object? sender, SelectionSetChangedEventArgs e)
    {
        Logger.LogConsoleVerbose("Got selection notification");
        // Checking/unchecking a row could affect the column checkbox...
        StateHasChanged();
    }

    private async void Query_Changed(object? sender, EventArgs e)
    {
        Logger.LogConsoleVerbose("Got notification");
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        StateHasChanged();
        CachingItemsListClient?.ClearCache();
        if(VirtualContainer != null) {
            await VirtualContainer.RefreshDataAsync();
        }
        StateHasChanged();
    }

    private void PerformInitialSort()
    {
        if(!string.IsNullOrWhiteSpace(QueryBuilderAccessor?.QueryBuilder.Sort.SortProperty)) {
            var property = decorator.TableProperties.FirstOrDefault(e => string.Equals(e.Property.Name, QueryBuilderAccessor.QueryBuilder.Sort.SortProperty, StringComparison.OrdinalIgnoreCase));
            if(property == null) {
                QueryBuilderAccessor.QueryBuilder.Sort.SortProperty = "";
            }
            else if(QueryBuilderAccessor.QueryBuilder.Sort.SortProperty != property.Property.Name) {
                SortBy(property, false);
                StateHasChanged();
            }
        }
    }

    private void FindGroup(ListItemInfo<TItem> item)
    {
        if(item.Item is IHierarchyEntity hierarchyItem) {
            item.GroupDepth = hierarchyItem.Lineage.GetLevel();
            return;
        }

        if(GroupFunc == null || item.Item == null) {
            return;
        }
        var group = GroupFunc(item.Item);
        if(group == null) {
            return;
        }

    }


    private bool AllSelected => SelectionAccessor?.SelectionSet.All() ?? false;

    private void SortBy(PropertyDescription property, bool reverseOrder = true)
    {
        if(QueryBuilderAccessor == null || property.Sort?.Type == SortType.NotSortable) {
            return;
        }

        var sort = property.Property.Name;
        if(sort == QueryBuilderAccessor.QueryBuilder.Sort.SortProperty) {
            if(reverseOrder) {
                QueryBuilderAccessor.QueryBuilder.Sort.Ascending = !QueryBuilderAccessor.QueryBuilder.Sort.Ascending;
            }
        }
        else {
            QueryBuilderAccessor.QueryBuilder.Sort.SortProperty = property.Property.Name;
            QueryBuilderAccessor.QueryBuilder.Sort.Ascending = true;
        }

        QueryBuilderAccessor.QueryBuilder.NotifyChanged();
    }

    private void Toggle(ListItemInfo<TItem> item)
    {
        Console.WriteLine($"Code {item.Item?.GetHashCode()}");
        item.IsExpanded = !item.IsExpanded;
        StateHasChanged();
    }

    public bool TryRefreshItem(TItem updatedItem, Func<TItem, bool>? matchPredicate = null)
    {
        var replaced = CachingItemsListClient?.TryRefreshItem(updatedItem, matchPredicate) ?? false;
        StateHasChanged();
        return replaced;
    }

    public async Task<bool> TryRemoveItemAsync(TItem removedItem)
    {
        StateHasChanged();

        var removed = CachingItemsListClient?.TryRemoveItem(removedItem) ?? false;
        if(VirtualContainer != null) {
            await VirtualContainer.RefreshDataAsync();
        }

        StateHasChanged();

        return removed;
    }

    private async ValueTask<ItemsProviderResult<ListItemInfo<TItem>>> GetItemsAsync(ItemsProviderRequest request)
    {
        if(ProjectionListClient == null || QueryBuilderAccessor == null) {
            return new ItemsProviderResult<ListItemInfo<TItem>>();
        }
        // Serialize access instead of bailing out early when a request is already in flight.
        // Returning an empty/zero-total result here (as a previous implementation did) races
        // with Virtualize's own concurrent requests during fast scrolling and causes Virtualize
        // to believe the list is empty, blanking out all rendered rows.
        await serviceLock.WaitAsync(request.CancellationToken);
        var builder = QueryBuilderAccessor.QueryBuilder;
        try {
            request.CancellationToken.ThrowIfCancellationRequested();
            builder.Skip = request.StartIndex;
            builder.Take = request.Count;
            var infos = await ProjectionListClient.GetItemsAsync(builder.Build(), request.CancellationToken);
            var result = new ItemsProviderResult<ListItemInfo<TItem>>(infos.Items, infos.Total);
            return result;
        }
        catch(OperationCanceledException) {
            // KLUDGE: The CancellationTokenSource is initiated in the Virtualize component, but it
            // can't handle the exception. Catch the exception here and return an empty result
            // instead.
            Logger.LogConsoleVerbose("Loading cancelled by request");
            return new ItemsProviderResult<ListItemInfo<TItem>>();
        }
        catch(DryException dex) {
            if(dex.ProblemDetails != null && dex.ProblemDetails.Status == 400) {
                Logger.LogConsoleError($"Error applying filter: {dex?.ProblemDetails?.Title}");
                return new ItemsProviderResult<ListItemInfo<TItem>>();
            }
            else {
                throw;
            }
        }
        finally {
            serviceLock.Release();
            StateHasChanged(); // update classes affected by InternalItems
        }
    }

    private int TotalColumns => (HasCheckboxColumn ? 1 : 0) +
        (HasRadioColumn ? 1 : 0) +
        (HasCommandsColumn ? 1 : 0) +
        decorator.TableProperties.Count;

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        // If table is removed but decorator remains, disconnect from events.
        SelectionAccessor?.SelectionSet.Changed -= Selection_Changed;
        SelectionAccessor = null;
        QueryBuilderAccessor?.QueryBuilder.OnChanged -= Query_Changed;
        QueryBuilderAccessor = null;
    }

    private readonly SemaphoreSlim serviceLock = new(1, 1);

}
