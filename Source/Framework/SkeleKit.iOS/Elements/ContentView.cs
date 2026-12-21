using System.Collections.Specialized;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace SkeleKit;

/// <summary>
/// A full screen: compose its tree into <see cref="ContentHost.Content"/> in the constructor.
/// </summary>
public abstract partial class ContentView : ContentHost
{
	bool searchScopesHooked;
	internal Thickness PageSystemInsets { get; private set; } = Thickness.Zero;
	internal bool PageIsRightToLeft { get; private set; }
	internal Thickness PageSafeArea { get; private set; } = Thickness.Zero;
	internal double PageKeyboardCover { get; private set; }
	internal double PageKeyboardOffset { get; private set; }
	internal bool PageKeyboardShown { get; private set; }


	protected ContentView()
	{
		Background = Colors.Background;
	}

	internal void UpdatePageSystemInsets(
		Thickness insets,
		bool isRightToLeft = false)
	{
		if (PageSystemInsets == insets && PageIsRightToLeft == isRightToLeft)
			return;

		PageSystemInsets = insets;
		PageIsRightToLeft = isRightToLeft;
		InvalidateSubtree();
	}

	internal void UpdatePageKeyboardShown(
		bool shown)
	{
		if (PageKeyboardShown == shown)
			return;

		PageKeyboardShown = shown;
		InvalidateSubtree();
	}

	internal void UpdatePageLayout(
		Thickness safeArea,
		double keyboardCover = 0,
		double keyboardOffset = 0)
	{
		if (PageSafeArea == safeArea
			&& PageKeyboardCover == keyboardCover
			&& PageKeyboardOffset == keyboardOffset)
			return;

		PageSafeArea = safeArea;
		PageKeyboardCover = keyboardCover;
		PageKeyboardOffset = keyboardOffset;
		InvalidateSubtree();
	}


	/// <summary>
	/// The navigation bar title.
	/// </summary>
	public Bindable<string?> Title
	{
		get => title;
		set => titleBinding = Register(titleBinding, value, value => Set(ref title, value, ApplyTitle, affectsMeasure: false));
	}
	string? title;
	Binding<string?>? titleBinding;

	/// <summary>
	/// Which edges the page's content keeps clear of the safe area.
	/// </summary>
	/// <remarks>
	/// The page itself always fills the controller, so its background extends beneath system UI.
	/// </remarks>
	public SafeAreaEdges SafeAreaEdges
	{
		get;
		set => Set(ref field, value);
	} = SafeAreaEdges.All;

	/// <summary>
	/// The least content insets the page keeps on each side, or zero for none.
	/// </summary>
	/// <remarks>
	/// The system safe area and the page's padding count toward the minimum instead of adding to it,
	/// so a home indicator is never padded twice, while a system that reports none — an iPad sheet's
	/// bottom — still keeps content off the edge. Only edges selected by <see cref="SafeAreaEdges"/>
	/// are raised. A <see cref="Detent.Content"/> sheet includes the raised insets in its measured
	/// height so the sheet does not have to scroll to reveal them. The bottom minimum makes way
	/// while the keyboard is up, since the keyboard then forms the page's bottom edge.
	/// </remarks>
	public Thickness MinimumContentInsets
	{
		get;
		set => Set(ref field, value);
	}

	/// <summary>
	/// Whether scrolling content passes under the navigation bar so the bar blurs over it.
	/// </summary>
	/// <remarks>
	/// On iOS 27.1 and later, the primary scroll view's background also extends under a vertical
	/// bar while its content remains inside the safe area.
	/// </remarks>
	public bool ScrollsUnderBars
	{
		get;
		set => Set(ref field, value);
	} = true;

	/// <summary>
	/// A fixed, full-width view below the navigation title that shares the navigation bar's visual treatment.
	/// </summary>
	/// <remarks>
	/// Scrolling content passes beneath this view and UIKit includes its measured height in the top content inset.
	/// On iOS 27, setting an accessory disables navigation-bar minimization because UIKit does not expose a
	/// custom accessory slot that participates in that transition.
	/// </remarks>
	public View? NavigationAccessory
	{
		get => navigationAccessory;
		set
		{
			if (ReferenceEquals(navigationAccessory, value))
				return;

			navigationAccessory?.SetParent(null);
			navigationAccessory = value;
			navigationAccessory?.SetParent(this);
			ApplyNavigationAccessoryCore();
		}
	}
	View? navigationAccessory;

	/// <summary>
	/// The treatment where scrolling content meets the page's top chrome, or null to inherit the app theme.
	/// </summary>
	/// <remarks>
	/// iOS 26 and later. The inherited default lets UIKit choose the appropriate treatment.
	/// </remarks>
	public ScrollEdgeStyle? TopScrollEdgeStyle
	{
		get;
		set
		{
			if (field == value)
				return;

			field = value;
			ApplyTopScrollEdgeStyleCore();
		}
	}

	/// <summary>
	/// How the navigation title is displayed, or null to inherit the app theme.
	/// </summary>
	public TitleStyle? NavigationTitleStyle { get; set; }

	/// <summary>
	/// When the navigation bar minimizes as this page scrolls.
	/// </summary>
	/// <remarks>
	/// iOS 27 and later. The default follows the system, which keeps horizontal bars expanded
	/// and lets vertical bars minimize on scroll. Ignored while <see cref="NavigationAccessory"/>
	/// is set.
	/// </remarks>
	public NavigationBarMinimize NavigationBarMinimizeBehavior
	{
		get;
		set
		{
			if (field == value)
				return;

			field = value;
			ApplyNavigationBarMinimizationCore();
		}
	} = NavigationBarMinimize.Automatic;

	internal NavigationBarMinimize EffectiveNavigationBarMinimizeBehavior =>
		NavigationAccessory is null
			? NavigationBarMinimizeBehavior
			: NavigationBarMinimize.Never;

	/// <summary>
	/// Whether the safe area changes while the navigation bar minimizes.
	/// </summary>
	/// <remarks>
	/// iOS 27 and later.
	/// </remarks>
	public NavigationBarMinimizeSafeArea NavigationBarMinimizeSafeAreaAdjustment
	{
		get;
		set
		{
			if (field == value)
				return;

			field = value;
			ApplyNavigationBarMinimizationCore();
		}
	} = NavigationBarMinimizeSafeArea.Automatic;

	/// <summary>
	/// When a minimized navigation bar returns to full size.
	/// </summary>
	/// <remarks>
	/// iOS 27 and later. <see cref="NavigationBarMinimizeRestore.AtScrollEdge"/> is honored with
	/// <see cref="NavigationBarMinimize.OnScrollDown"/>.
	/// </remarks>
	public NavigationBarMinimizeRestore NavigationBarMinimizeRestorationBehavior
	{
		get;
		set
		{
			if (field == value)
				return;

			field = value;
			ApplyNavigationBarMinimizationCore();
		}
	} = NavigationBarMinimizeRestore.Automatic;

	/// <summary>
	/// Hides the navigation bar for this page.
	/// </summary>
	public bool HidesNavigationBar { get; set; }

	/// <summary>
	/// The back button title the next pushed page shows, or null for this page's title.
	/// </summary>
	public Bindable<string?> BackButtonTitle
	{
		get => backButtonTitle;
		set => backButtonTitleBinding = Register(backButtonTitleBinding, value, value => Set(ref backButtonTitle, value, ApplyPageChrome, affectsMeasure: false));
	}
	string? backButtonTitle;
	Binding<string?>? backButtonTitleBinding;

	/// <summary>
	/// How the next pushed page's back button represents this page.
	/// </summary>
	public BackButtonStyle BackButtonStyle { get; set; }

	/// <summary>
	/// The small line of text above the navigation title, or null for none.
	/// </summary>
	public Bindable<string?> Prompt
	{
		get => prompt;
		set => promptBinding = Register(promptBinding, value, value => Set(ref prompt, value, ApplyPrompt, affectsMeasure: false));
	}
	string? prompt;
	Binding<string?>? promptBinding;

	/// <summary>
	/// The status bar look for this page.
	/// </summary>
	public Bindable<StatusBarStyle> StatusBar
	{
		get => statusBar;
		set => statusBarBinding = Register(statusBarBinding, value, value => Set(ref statusBar, value, ApplyPageChrome, affectsMeasure: false));
	}
	StatusBarStyle statusBar;
	Binding<StatusBarStyle>? statusBarBinding;

	/// <summary>
	/// The tint for this page's bar buttons and back button, or null for the automatic bar tint.
	/// </summary>
	/// <remarks>
	/// Setting this overrides the tint for the whole bar. When it is null, non-prominent items
	/// use the system label color on iOS 26 and later, while prominent items use the app tint.
	/// Earlier versions use the app tint for all items.
	/// </remarks>
	public Bindable<Color?> BarTint
	{
		get => barTint;
		set => barTintBinding = Register(barTintBinding, value, value => Set(ref barTint, value, ApplyPageChrome, affectsMeasure: false));
	}
	Color? barTint;
	Binding<Color?>? barTintBinding;

	/// <summary>
	/// The navigation title's color, or null for the system default.
	/// </summary>
	public Bindable<Color?> TitleColor
	{
		get => titleColor;
		set => titleColorBinding = Register(titleColorBinding, value, value => Set(ref titleColor, value, ApplyPageChrome, affectsMeasure: false));
	}
	Color? titleColor;
	Binding<Color?>? titleColorBinding;

	/// <summary>
	/// The expanded large title's color, or null for the system default.
	/// </summary>
	public Bindable<Color?> LargeTitleColor
	{
		get => largeTitleColor;
		set => largeTitleColorBinding = Register(largeTitleColorBinding, value, value => Set(ref largeTitleColor, value, ApplyPageChrome, affectsMeasure: false));
	}
	Color? largeTitleColor;
	Binding<Color?>? largeTitleColorBinding;

	/// <summary>
	/// Asked before the page is left, so unsaved changes can veto leaving.
	/// </summary>
	/// <remarks>
	/// Fires for the back button, a sheet swipe or a popover tap-out; return <c>false</c> to stay.<br/>
	/// Leave it null while nothing needs guarding, which also disables the interactive pop-back swipe.
	/// </remarks>
	public Func<Task<bool>>? ConfirmLeave
	{
		get;
		set
		{
			field = value;
			ApplyLeaveGuardCore();
		}
	}

	/// <summary>
	/// Hides the tab bar while this page is on top of the stack.
	/// </summary>
	public bool HidesTabBar { get; set; }

	/// <summary>
	/// Command invoked when this page's tab is tapped while already selected, replacing the default pop-to-root / scroll-to-top.
	/// </summary>
	public ICommand? TabReselectedCommand { get; set; }

	/// <summary>
	/// The parameter passed to <see cref="TabReselectedCommand"/>.
	/// </summary>
	public object? TabReselectedCommandParameter { get; set; }

	/// <summary>
	/// The badge on this page's tab bar item, or null for none.
	/// </summary>
	/// <remarks>
	/// Applies before the tab is opened.
	/// </remarks>
	public Bindable<string?> TabBadge
	{
		get => tabBadge;
		set => tabBadgeBinding = Register(tabBadgeBinding, value, value =>
		{
			// not routed through Set's apply: the badge must land on a tab that was never realized
			tabBadge = value;
			ApplyTabBadge();
		});
	}
	string? tabBadge;
	Binding<string?>? tabBadgeBinding;

	/// <summary>
	/// The badge's background color, or null for the system red.
	/// </summary>
	public Bindable<Color?> TabBadgeColor
	{
		get => tabBadgeColor;
		set => tabBadgeColorBinding = Register(tabBadgeColorBinding, value, value => Set(ref tabBadgeColor, value, ApplyTabBadge, affectsMeasure: false));
	}
	Color? tabBadgeColor;
	Binding<Color?>? tabBadgeColorBinding;

	/// <summary>
	/// Entries in the navigation bar.
	/// </summary>
	public IList<ToolbarItem> ToolbarItems { get; } = [];

	/// <summary>
	/// Entries along the screen's bottom edge.
	/// </summary>
	/// <remarks>
	/// The toolbar stays hidden while a tab bar occupies the bottom edge.
	/// A pushed page can set <see cref="HidesTabBar"/> to show its bottom toolbar in place of the tab bar.
	/// </remarks>
	public IList<ToolbarItem> BottomToolbarItems { get; } = [];

	/// <summary>
	/// Placeholder for the navigation bar's search field.
	/// </summary>
	/// <remarks>
	/// Setting it shows the search bar.
	/// </remarks>
	public Bindable<string?> SearchPlaceholder
	{
		get => searchPlaceholder;
		set => searchPlaceholderBinding = Register(searchPlaceholderBinding, value, value => Set(ref searchPlaceholder, value, ApplySearchConfiguration, affectsMeasure: false));
	}
	string? searchPlaceholder;
	Binding<string?>? searchPlaceholderBinding;

	/// <summary>
	/// Whether the search bar collapses into the bar as the content scrolls.
	/// </summary>
	public bool HidesSearchBarWhenScrolling { get; set; }

	/// <summary>
	/// Whether the content dims behind an active search.
	/// </summary>
	public bool SearchObscuresBackground { get; set; }

	/// <summary>
	/// Titles of the scope buttons under an active search field. Empty for none.
	/// </summary>
	public BindableList<string> SearchScopes
	{
		get => new(searchScopes);
		set => searchScopesBinding = Register(searchScopesBinding, value.Expression, value.Value, SetSearchScopes);
	}
	IReadOnlyList<string> searchScopes = new List<string>();
	Binding<IReadOnlyList<string>?>? searchScopesBinding;

	/// <summary>
	/// Whether search scopes stay hidden until the search field contains text.
	/// </summary>
	public bool HidesSearchScopesWhenEmpty { get; set; }

	/// <summary>
	/// The search field's text.
	/// </summary>
	public Bindable<string> SearchText
	{
		get => searchText;
		set => searchTextBinding = Register(searchTextBinding, value, value => Set(ref searchText, value ?? string.Empty, ApplySearchText, affectsMeasure: false));
	}
	string searchText = string.Empty;
	Binding<string>? searchTextBinding;

	/// <summary>
	/// The selected search scope index.
	/// </summary>
	public Bindable<int> SearchScopeIndex
	{
		get => searchScopeIndex;
		set => searchScopeIndexBinding = Register(searchScopeIndexBinding, value, value => Set(ref searchScopeIndex, value, ApplySearchScope, affectsMeasure: false));
	}
	int searchScopeIndex;
	Binding<int>? searchScopeIndexBinding;

	/// <summary>
	/// Invoked as the user types in the search field.
	/// </summary>
	public Action<string>? SearchChanged { get; set; }

	/// <summary>
	/// Invoked with the selected index when the user switches search scope.
	/// </summary>
	public Action<int>? SearchScopeChanged { get; set; }

	/// <summary>
	/// Command invoked when the user submits the current search text.
	/// </summary>
	public ICommand? SearchCommand { get; set; }

	/// <summary>
	/// Invoked when the user cancels out of the search field.
	/// </summary>
	public Action? SearchCanceled { get; set; }
	internal string? BackButtonTitleValue => backButtonTitle;
	internal StatusBarStyle StatusBarValue => statusBar;
	internal Color? BarTintValue => barTint;
	internal Color? TitleColorValue => titleColor;
	internal Color? LargeTitleColorValue => largeTitleColor;
	internal string? SearchPlaceholderValue => searchPlaceholder;
	internal IReadOnlyList<string> SearchScopeValues => searchScopes;

	void SetSearchScopes(
		IReadOnlyList<string>? value)
	{
		if (searchScopesHooked && searchScopes is INotifyCollectionChanged old)
			old.CollectionChanged -= OnSearchScopesChanged;

		searchScopes = value ?? [];

		if (searchScopesHooked && searchScopes is INotifyCollectionChanged live)
			live.CollectionChanged += OnSearchScopesChanged;

		ApplySearchConfiguration();
	}

	void HookSearchScopes()
	{
		if (searchScopesHooked)
			return;

		searchScopesHooked = true;
		if (searchScopes is INotifyCollectionChanged live)
			live.CollectionChanged += OnSearchScopesChanged;
	}

	void UnhookSearchScopes()
	{
		if (!searchScopesHooked)
			return;

		if (searchScopes is INotifyCollectionChanged live)
			live.CollectionChanged -= OnSearchScopesChanged;

		searchScopesHooked = false;
	}

	void OnSearchScopesChanged(
		object? sender,
		NotifyCollectionChangedEventArgs args) =>
		ApplySearchConfiguration();

	void ApplyTitle() =>
		ApplyTitleCore();

	void ApplyPrompt() =>
		ApplyPromptCore();

	void ApplySearchText() =>
		ApplySearchTextCore();

	void ApplySearchScope() =>
		ApplySearchScopeCore();

	void ApplyPageChrome() =>
		ApplyPageChromeCore();

	void ApplySearchConfiguration() =>
		ApplySearchConfigurationCore();

	partial void ApplyTitleCore();

	partial void ApplyPromptCore();

	partial void ApplySearchTextCore();

	partial void ApplySearchScopeCore();

	partial void ApplyPageChromeCore();

	partial void ApplySearchConfigurationCore();

	partial void ApplyTabBadgeCore();

	partial void ApplyLeaveGuardCore();

	partial void ApplyNavigationAccessoryCore();

	partial void ApplyTopScrollEdgeStyleCore();

	partial void ApplyNavigationBarMinimizationCore();


	/// <summary>
	/// Raised once, the first time the page is realized.
	/// </summary>
	protected virtual void OnLoaded()
	{ }

	/// <summary>
	/// Raised when the page's tree is torn down.
	/// </summary>
	protected virtual void OnUnloaded()
	{ }

	/// <summary>
	/// Raised before the page appears on screen.
	/// </summary>
	protected virtual void OnAppearing()
	{ }

	/// <summary>
	/// Raised after the page appears on screen.
	/// </summary>
	protected virtual void OnAppeared()
	{ }

	/// <summary>
	/// Raised before the page leaves the screen.
	/// </summary>
	protected virtual void OnDisappearing()
	{ }

	/// <summary>
	/// Raised after the page leaves the screen.
	/// </summary>
	protected virtual void OnDisappeared()
	{ }


	internal void NotifySearch(
		string text)
	{
		text ??= string.Empty;

		Set(ref searchText, text, affectsMeasure: false);
		searchTextBinding?.PushToSource(text);
		SearchChanged?.Invoke(text);
	}

	internal void NotifySearchScope(
		int index)
	{
		Set(ref searchScopeIndex, index, affectsMeasure: false);
		searchScopeIndexBinding?.PushToSource(index);
		SearchScopeChanged?.Invoke(index);
	}

	internal void NotifySearchSubmitted()
	{
		if (SearchCommand is ICommand command && command.CanExecute(searchText))
			command.Execute(searchText);
	}

	internal void NotifySearchCanceled() =>
		SearchCanceled?.Invoke();

	internal void NotifyLoaded() =>
		OnLoaded();

	internal void NotifyUnloaded() =>
		OnUnloaded();

	internal void NotifyAppearing()
	{
		PageWillAppear();
		OnAppearing();
	}

	internal void NotifyAppeared() =>
		OnAppeared();

	internal void NotifyDisappearing() =>
		OnDisappearing();

	internal void NotifyDisappeared() =>
		OnDisappeared();

	private protected override void PropagateBindingContext()
	{
		base.PropagateBindingContext();
		NavigationAccessory?.OnBindingContextChanged();
	}

	private protected override void InvalidateChildren()
	{
		base.InvalidateChildren();
		NavigationAccessory?.InvalidateSubtree();
	}

	internal override void ReapplyVisuals()
	{
		base.ReapplyVisuals();
		NavigationAccessory?.ReapplyVisuals();
	}

	internal override void PageWillAppear()
	{
		base.PageWillAppear();
		NavigationAccessory?.PageWillAppear();
	}

	internal override void TintChanged()
	{
		base.TintChanged();

		if (NavigationAccessory is { LocalTint: null } accessory)
			accessory.TintChanged();
	}

	internal void ApplyTabBadge() =>
		ApplyTabBadgeCore();


	Thickness PageContentInsets
	{
		get
		{
			Thickness content = ContentInsets;
			Thickness extra = PageExtraInsets;

			return new(
				content.Left + extra.Left,
				content.Top + extra.Top,
				content.Right + extra.Right,
				content.Bottom + extra.Bottom);
		}
	}

	/// <summary>
	/// Additional inset for popover chrome such as the arrow, independent of
	/// <see cref="SafeAreaEdges"/>.
	/// </summary>
	internal Thickness PopoverInsets { get; set; }

	/// <summary>
	/// What the page insets beyond its content padding: the safe area on the edges
	/// <see cref="SafeAreaEdges"/> selects, raised to <see cref="MinimumContentInsets"/>;
	/// plus any popover chrome such as the arrow.
	/// </summary>
	internal Thickness PageExtraInsets
	{
		get
		{
			Thickness content = ContentInsets;
			Thickness safe = PageSafeArea;
			Thickness minimum = MinimumContentInsets;
			Thickness popover = PopoverInsets;

			// the keyboard forms the bottom edge while it's up, so there's nothing to keep clear of
			if (PageKeyboardShown)
				minimum = minimum with { Bottom = 0 };
			SafeAreaEdges edges = SafeAreaEdges;

			return new(
				(edges.HasFlag(SafeAreaEdges.Leading) ? Math.Max(safe.Left, minimum.Left - content.Left) : 0) + popover.Left,
				(edges.HasFlag(SafeAreaEdges.Top) ? Math.Max(safe.Top, minimum.Top - content.Top) : 0) + popover.Top,
				(edges.HasFlag(SafeAreaEdges.Trailing) ? Math.Max(safe.Right, minimum.Right - content.Right) : 0) + popover.Right,
				(edges.HasFlag(SafeAreaEdges.Bottom) ? Math.Max(safe.Bottom, minimum.Bottom - content.Bottom) : 0) + popover.Bottom);
		}
	}

	Size MeasureContent(
		Size availableSize,
		Thickness insets,
		double bottomCover = 0)
	{
		Thickness constraints = new(
			insets.Left,
			insets.Top,
			insets.Right,
			insets.Bottom + bottomCover);
		Size inner = availableSize.Deflate(constraints);

		if (Content is not View content)
			return new(insets.Horizontal, insets.Vertical);

		content.Measure(inner);

		return content.DesiredSize.Inflate(insets);
	}

	internal Size MeasurePageContent(
		Size availableSize) =>
		MeasureContent(availableSize, ContentInsets);


	/// <inheritdoc/>
	protected override Size MeasureOverride(
		Size availableSize) =>
		MeasureContent(availableSize, PageContentInsets, PageKeyboardCover);

	/// <inheritdoc/>
	protected override Size ArrangeOverride(
		Size finalSize)
	{
		if (Content is View content)
		{
			Thickness insets = PageContentInsets;
			Size contentSize = finalSize.Deflate(new(
				insets.Left,
				insets.Top,
				insets.Right,
				insets.Bottom + PageKeyboardCover));
			PrepareContentLayoutCore(content);
			content.Arrange(new(insets.Left, insets.Top - PageKeyboardOffset, contentSize.Width, contentSize.Height));
		}

		return finalSize;
	}

	partial void PrepareContentLayoutCore(
		View content);
}

/// <summary>
/// A page bound to a typed ViewModel: bind with <c>Bind(...)</c>.
/// </summary>
/// <typeparam name="TViewModel">The ViewModel type driving the page.</typeparam>
public abstract class ContentView<TViewModel> : ContentView
	where TViewModel : class
{
	/// <summary>
	/// Starts a binding that can only write control values to the ViewModel.
	/// </summary>
	/// <returns>A source-only binding builder.</returns>
	protected static ToSourceBindingBuilder<TViewModel> Bind() =>
		BindingFactory.Bind<TViewModel>();


	/// <summary>
	/// Binds one way to a ViewModel property.
	/// </summary>
	/// <typeparam name="T">The bound value type.</typeparam>
	/// <param name="read">The ViewModel property to read.</param>
	/// <param name="path">The source lambda, captured automatically to derive the property path.</param>
	/// <returns>The binding expression.</returns>
	protected static BindingExpression<TViewModel, TViewModel, T> Bind<T>(
		Func<TViewModel, T> read,
		[CallerArgumentExpression(nameof(read))] string? path = null) =>
		BindingFactory.Bind(read, path);


	/// <summary>
	/// Stores the ViewModel, so the derived constructor composes its tree against it directly.
	/// </summary>
	/// <param name="viewModel">The ViewModel driving this page.</param>
	protected ContentView(
		TViewModel viewModel)
	{
		ViewModel = viewModel;
		BindingContext = viewModel;
	}


	/// <summary>
	/// The ViewModel this page was built around. Bindings resolve against it.
	/// </summary>
	public TViewModel ViewModel { get; }
}
