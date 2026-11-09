namespace SkeleKit;

internal sealed class SkeleSplit : UISplitViewController
{
	internal static event Action<SkeleSplit>? CollapsedChanged;

	readonly SplitViewColumn navigationColumn;
	readonly SplitDelegate? splitDelegate;
	readonly UISplitViewControllerDisplayMode expandedDisplayMode;
	readonly double collapseBelow;
	UINavigationController? visibleNavigationStack;
	bool? effectiveCollapsed;
	bool narrow;


	public SkeleSplit(
		SplitViewBuilder builder) : base(Native(builder.SplitStyle))
	{
		navigationColumn = builder.NavigationTarget;
		collapseBelow = builder.CollapseBelowWidth;
		PrimaryEdge = Native(builder.PrimaryColumnEdge);
		PreferredSplitBehavior = Native(builder.BehaviorPreference);
		expandedDisplayMode = Native(
			builder.DisplayPreference,
			builder.BehaviorPreference,
			builder.SplitStyle);
		PreferredDisplayMode = expandedDisplayMode;
		Delegate = splitDelegate = new(this);
	}

	public SkeleSplit(
		ObjCRuntime.NativeHandle handle) : base(handle)
	{ }


	internal UINavigationController? NavigationStack
	{
		get
		{
			if (Collapsed)
			{
				if (GetViewController(UISplitViewControllerColumn.Compact) is UINavigationController compact)
					return compact;

				if (ViewControllers?.LastOrDefault() is UINavigationController visible)
					return visible;
			}

			return GetViewController(NavigationColumn) as UINavigationController;
		}
	}

	UISplitViewControllerColumn NavigationColumn =>
		navigationColumn is SplitViewColumn.Inspector
			&& !OperatingSystem.IsIOSVersionAtLeast(26)
				? UISplitViewControllerColumn.Secondary
				: Native(navigationColumn);

	internal bool EffectiveCollapsed =>
		Collapsed || narrow;


	sealed class SplitDelegate(
		SkeleSplit split) : UISplitViewControllerDelegate
	{
		public override UISplitViewControllerColumn GetTopColumnForCollapsing(
			UISplitViewController splitViewController,
			UISplitViewControllerColumn proposedTopColumn) =>
			splitViewController.GetViewController(UISplitViewControllerColumn.Compact) is not null
				? UISplitViewControllerColumn.Compact
				: split.NavigationColumn;
	}

	internal static UISplitViewControllerColumn Native(
		SplitViewColumn column)
	{
		if (column is SplitViewColumn.Inspector)
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(26))
				throw new PlatformNotSupportedException("The split view inspector column requires iOS 26 or later.");

			return UISplitViewControllerColumn.Inspector;
		}

		return column switch
		{
			SplitViewColumn.Primary => UISplitViewControllerColumn.Primary,
			SplitViewColumn.Supplementary => UISplitViewControllerColumn.Supplementary,
			SplitViewColumn.Secondary => UISplitViewControllerColumn.Secondary,
			SplitViewColumn.Compact => UISplitViewControllerColumn.Compact,
			_ => UISplitViewControllerColumn.Secondary
		};
	}

	static UISplitViewControllerStyle Native(
		SplitViewStyle style) =>
		style is SplitViewStyle.TripleColumn
			? UISplitViewControllerStyle.TripleColumn
			: UISplitViewControllerStyle.DoubleColumn;

	static UISplitViewControllerPrimaryEdge Native(
		SplitViewEdge edge) =>
		edge is SplitViewEdge.Trailing
			? UISplitViewControllerPrimaryEdge.Trailing
			: UISplitViewControllerPrimaryEdge.Leading;

	static UISplitViewControllerSplitBehavior Native(
		SplitViewBehavior behavior) =>
		behavior switch
		{
			SplitViewBehavior.SideBySide => UISplitViewControllerSplitBehavior.Tile,
			SplitViewBehavior.Overlay => UISplitViewControllerSplitBehavior.Overlay,
			SplitViewBehavior.Displace => UISplitViewControllerSplitBehavior.Displace,
			_ => UISplitViewControllerSplitBehavior.Automatic
		};

	static UISplitViewControllerDisplayMode Native(
		SplitViewDisplay display,
		SplitViewBehavior behavior,
		SplitViewStyle style) =>
		display switch
		{
			SplitViewDisplay.SecondaryOnly => UISplitViewControllerDisplayMode.SecondaryOnly,
			SplitViewDisplay.TwoColumns when behavior is SplitViewBehavior.Overlay =>
				UISplitViewControllerDisplayMode.OneOverSecondary,
			SplitViewDisplay.TwoColumns => UISplitViewControllerDisplayMode.OneBesideSecondary,
			SplitViewDisplay.AllColumns when style is SplitViewStyle.DoubleColumn
				&& behavior is SplitViewBehavior.Overlay => UISplitViewControllerDisplayMode.OneOverSecondary,
			SplitViewDisplay.AllColumns when style is SplitViewStyle.DoubleColumn =>
				UISplitViewControllerDisplayMode.OneBesideSecondary,
			SplitViewDisplay.AllColumns when behavior is SplitViewBehavior.Overlay =>
				UISplitViewControllerDisplayMode.TwoOverSecondary,
			SplitViewDisplay.AllColumns when behavior is SplitViewBehavior.Displace =>
				UISplitViewControllerDisplayMode.TwoDisplaceSecondary,
			SplitViewDisplay.AllColumns => UISplitViewControllerDisplayMode.TwoBesideSecondary,
			_ => UISplitViewControllerDisplayMode.Automatic
		};

	internal void ApplyWeights(
		SplitViewBuilder builder)
	{
		SplitViewColumn[] columns = builder.Columns.Keys
			.Where(column => column is not SplitViewColumn.Compact)
			.Where(column => column is not SplitViewColumn.Inspector || OperatingSystem.IsIOSVersionAtLeast(26))
			.ToArray();

		if (!columns.Any(builder.ColumnWeights.ContainsKey))
			return;

		double total = columns.Sum(column => builder.ColumnWeights.GetValueOrDefault(column, 1));
		foreach (SplitViewColumn column in columns)
		{
			nfloat fraction = (nfloat)(builder.ColumnWeights.GetValueOrDefault(column, 1) / total);

			switch (column)
			{
				case SplitViewColumn.Primary:
					PreferredPrimaryColumnWidthFraction = fraction;
					MaximumPrimaryColumnWidth = (nfloat)double.PositiveInfinity;
					break;
				case SplitViewColumn.Supplementary:
					PreferredSupplementaryColumnWidthFraction = fraction;
					MaximumSupplementaryColumnWidth = (nfloat)double.PositiveInfinity;
					break;
				case SplitViewColumn.Secondary when OperatingSystem.IsIOSVersionAtLeast(26):
					PreferredSecondaryColumnWidthFraction = fraction;
					break;
				case SplitViewColumn.Inspector when OperatingSystem.IsIOSVersionAtLeast(26):
					PreferredInspectorColumnWidthFraction = fraction;
					MaximumInspectorColumnWidth = (nfloat)double.PositiveInfinity;
					break;
			}
		}
	}

	void UpdateNarrowMode()
	{
		if (collapseBelow <= 0 || View is not UIView view || view.Bounds.Width <= 0)
			return;

		bool shouldNarrow = view.Bounds.Width < collapseBelow;

		if (shouldNarrow == narrow)
			return;

		narrow = shouldNarrow;
		PreferredDisplayMode = narrow
			? UISplitViewControllerDisplayMode.SecondaryOnly
			: expandedDisplayMode;
		PresentsWithGesture = !narrow;
		UpdateDisplayModeButton();
	}

	void UpdateDisplayModeButton()
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(27, 1))
			return;

#pragma warning disable CA1416 // DisplayModeButtonVisibility is only available in the iOS 27.1 SDK
		DisplayModeButtonVisibility = narrow
			? UISplitViewControllerDisplayModeButtonVisibility.Never
			: UISplitViewControllerDisplayModeButtonVisibility.Automatic;
#pragma warning restore CA1416
	}

	void NotifyCollapsedChanged()
	{
		if (effectiveCollapsed == EffectiveCollapsed)
			return;

		bool? wasCollapsed = effectiveCollapsed;
		effectiveCollapsed = EffectiveCollapsed;

		// the first observation only records the starting state
		if (wasCollapsed is not null)
			CollapsedChanged?.Invoke(this);
	}

	public override void ViewDidLayoutSubviews()
	{
		base.ViewDidLayoutSubviews();

		UpdateNarrowMode();
		NotifyCollapsedChanged();

		if (!OperatingSystem.IsIOSVersionAtLeast(27))
			return;

		UINavigationController? current = NavigationStack;
		if (ReferenceEquals(current, visibleNavigationStack))
			return;

		UINavigationController? previous = visibleNavigationStack;
		visibleNavigationStack = current;
		SkeleApplication.Current?.SplitNavigationStackChanged(this, previous, current);
	}
}
