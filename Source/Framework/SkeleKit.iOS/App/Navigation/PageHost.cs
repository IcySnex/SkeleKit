using System.Reflection.Metadata;
using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Windows.Input;
using CoreAnimation;
using ObjCRuntime;

namespace SkeleKit;

internal interface INavigationAccessoryScrollSource
{
	event Action<double>? ScrollOffsetChanged;
}

internal sealed class PageHost : UIViewController
{
	sealed class SheetGuard : UIAdaptivePresentationControllerDelegate
	{
		readonly PageHost? host;

		public SheetGuard(
			PageHost host)
		{
			this.host = host;
		}

		// ReSharper disable once UnusedMember.Local
		public SheetGuard(
			NativeHandle handle) : base(handle)
		{ }


		public override void DidAttemptToDismiss(
			UIPresentationController presentationController) =>
			host?.ConfirmDismiss();

		public override bool ShouldDismiss(
			UIPresentationController presentationController)
		{
			if (presentationController is not UIPopoverPresentationController)
				return true;

			host?.ConfirmDismiss();
			return false;
		}

		public override UIModalPresentationStyle GetAdaptivePresentationStyle(
			UIPresentationController forPresentationController) =>
			UIModalPresentationStyle.None;
	}


	static readonly List<WeakReference<PageHost>> Live = [];
	static readonly UIImage TransparentScopeBackground = new();
	static readonly ConditionalWeakTable<UINavigationController, PageHost> PendingDetentPages = [];
	static readonly ConditionalWeakTable<UINavigationController, object> DeferredContentDetents = [];
	static readonly object DeferredDetentMarker = new();

	static IUIViewControllerTransitionCoordinator? appearingTransition;


	internal static IUIViewControllerTransitionCoordinator? InteractiveTintTransition =>
		appearingTransition is { InitiallyInteractive: true } ? appearingTransition : null;


	static UIView? FirstResponder(
		UIView view)
	{
		if (view.IsFirstResponder)
			return view;

		foreach (UIView child in view.Subviews)
		{
			if (FirstResponder(child) is UIView found)
				return found;
		}

		return null;
	}

	static bool IsWithin(
		UIView ancestor,
		UIView? view)
	{
		while (view is not null)
		{
			if (ReferenceEquals(view, ancestor))
				return true;

			view = view.Superview;
		}

		return false;
	}

	internal static void ReloadLive()
	{
		if (!MetadataUpdater.IsSupported)
			return;

		UIApplication.SharedApplication.InvokeOnMainThread(() =>
		{
			ForEachLive(host => host.Reload());
		});
	}

	internal static void TintChanged() =>
		ForEachLive(host =>
		{
			host.Page?.AppTintChanged();

			if (host.IsViewLoaded
				&& host.Page is ContentView page
				&& ReferenceEquals(host.NavigationController?.TopViewController, host))
			{
				host.ApplyNavigationTint(page);
				host.ApplyToolbarTint(page);
			}
		});

	internal static void TopScrollEdgeStyleChanged() =>
		ForEachLive(host =>
		{
			if (!host.IsViewLoaded || host.Page is not ContentView page)
				return;

			if (page.NavigationAccessory is null)
				host.ApplyTopScrollEdgeStyle(page);
			else
				host.NavigationAccessoryChanged();
		});

	internal static void TitleStyleChanged() =>
		ForEachLive(host =>
		{
			if (ReferenceEquals(host.NavigationController?.TopViewController, host))
				host.ApplyTitleStyleChange();
		});

	static void ForEachLive(
		Action<PageHost> action)
	{
		for (int index = Live.Count - 1; index >= 0; index--)
		{
			if (Live[index].TryGetTarget(out PageHost? host))
				action(host);
			else
				Live.RemoveAt(index);
		}
	}

	static void RemoveLive(
		PageHost target)
	{
		for (int index = Live.Count - 1; index >= 0; index--)
		{
			if (!Live[index].TryGetTarget(out PageHost? host) || ReferenceEquals(host, target))
				Live.RemoveAt(index);
		}
	}

	internal static View? FindScrolling(
		View view)
	{
		if (view.Scrolls)
			return view;

		if (view is Container container)
		{
			foreach (View child in container.LogicalChildren)
			{
				if (FindScrolling(child) is View match)
					return match;
			}
		}

		return null;
	}


	// ReSharper disable once CollectionNeverQueried.Local
	readonly List<UIAction> menuActions = [];
	readonly List<ToolbarItem> observedItems = [];
	readonly List<ICommand> observedToolbarCommands = [];
	readonly Dictionary<UIBarButtonItem, ToolbarAction> nativeToolbarItems = [];
	// natives persist across applies so adding or removing an item fades instead of rebuilding the bar
	readonly Dictionary<ToolbarAction, UIBarButtonItem> toolbarNatives = [];

	UITapGestureRecognizer? dismissKeyboard;
	UIView? keyboardFocus;
	nfloat keyboardCover;
	bool usesSystemScrollInsets;
	IUITraitChangeRegistration? themeChange;
	UISearchController? search;
	UIAction? backAction;
	UIBarButtonItemGroup? sidebarRecoveryGroup;
	SheetGuard? dismissGuard;
	bool hasContentDetent;
	bool contentDetentPending;
	bool textSizeOutdated;
	double filledHeight;
	bool hasAppeared;
	bool sizesToPopover;
	Size popoverMaximum;
	nfloat contentWidth;
	nfloat contentChrome;
	UINavigationBarAppearance? savedScrollEdgeAppearance;
	UINavigationBarAppearance? savedCompactScrollEdgeAppearance;
	bool preservesNavigationBarAppearance;
	bool hasCustomNavigationBarMinimization;
	UIView? navigationAccessoryHost;
	UIView? navigationAccessoryContent;
	UIVisualEffectView? navigationAccessoryMaterial;
	View? hostedNavigationAccessory;
	INavigationAccessoryScrollSource? navigationAccessoryScrollSource;
	UIScrollEdgeElementContainerInteraction? navigationAccessoryScrollEdge;
	UIScrollView? topScrollEdgeScrollView;
	UIScrollEdgeEffectStyle? previousTopScrollEdgeStyle;
	UIScrollEdgeEffectStyle? appliedTopScrollEdgeStyle;
	bool topScrollEdgeHidden;
	bool? previousTopScrollEdgeHidden;
	bool verticalBarEdgeKnown;
	UIVerticalBarEdge verticalBarEdge;
	bool verticalNavigationBarKnown;
	bool verticalNavigationBar;
	View? barBleedView;
	nfloat navigationAccessoryHeight;
	nfloat navigationAccessoryBaseInset;
	double navigationAccessoryScrollOffset;

	public PageHost(
		ContentView page)
	{
		Page = page;
		page.Host = this;

		HidesBottomBarWhenPushed = page.HidesTabBar;

		NSNotificationCenter.DefaultCenter.AddObserver(
			this,
			new("keyboardFrameChanged:"),
			UIKeyboard.WillChangeFrameNotification,
			null);
		NSNotificationCenter.DefaultCenter.AddObserver(
			this,
			new("keyboardHidden:"),
			UIKeyboard.WillHideNotification,
			null);
		NSNotificationCenter.DefaultCenter.AddObserver(
			this,
			new("contentSizeChanged:"),
			UIApplication.ContentSizeCategoryChangedNotification,
			null);

		Live.Add(new(this));
	}

	public PageHost(
		NativeHandle handle) : base(handle)
	{ }


	internal new UITab? Tab { get; set; }


	public ContentView? Page { get; private set; }


	internal void AttachContentDetent() =>
		hasContentDetent = true;

	internal bool HasContentDetent =>
		hasContentDetent;

	internal double MaximumDetentValue { get; set; }

	// keeps the sheet at this height, whatever its page needs
	internal double? HeldContentHeight { get; set; }

	// before iOS 16 the root page keeps the sheet's detents to rebuild them when the content changes
	internal IReadOnlyList<Detent>? SheetDetents { get; set; }

	internal static void SetPendingDetentPage(
		UINavigationController stack,
		PageHost? page)
	{
		PendingDetentPages.Remove(stack);

		if (page is not null)
			PendingDetentPages.Add(stack, page);
	}

	internal PageHost ContentPage()
	{
		// a push measures its incoming page before the transition starts so the sheet can grow
		// before UIKit snapshots the navigation transition
		if (NavigationController is UINavigationController stack
			&& PendingDetentPages.TryGetValue(stack, out PageHost? pending)
			&& pending.IsViewLoaded
			&& pending.View is UIView pendingView
			&& pendingView.Bounds.Width > 0)
			return pending;

		// during a push the incoming page may not be laid out yet; it re-measures when it appears
		if (NavigationController?.TopViewController is not PageHost top
			|| !top.IsViewLoaded
			|| top.View is not UIView view
			|| view.Bounds.Width <= 0)
			return this;

		return top;
	}

	internal void ContentMeasureInvalidated()
	{
		if (contentDetentPending || !hasContentDetent)
			return;

		if (NavigationController is UINavigationController deferred
			&& DeferredContentDetents.TryGetValue(deferred, out _))
			return;

		contentDetentPending = true;

		CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
		{
			contentDetentPending = false;

			if (NavigationController is not UINavigationController stack
				|| DeferredContentDetents.TryGetValue(stack, out _)
				|| stack.SheetPresentationController is not UISheetPresentationController sheet)
				return;

			ResizeSheet(stack, sheet);
		});
	}

	static void ResizeSheet(
		UINavigationController stack,
		UISheetPresentationController sheet)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(16))
		{
			Navigator.RefreshSystemDetents(stack, sheet);
			return;
		}

		if (UIAccessibility.IsReduceMotionEnabled)
			sheet.InvalidateDetents();
		else
			sheet.AnimateChanges(sheet.InvalidateDetents);
	}

	void ApplyPopDetent(
		IUIViewControllerTransitionCoordinator? transition)
	{
		// a first appearance is presentation or push; only a returning page changes the sheet
		if (!hasAppeared || NavigationController is not UINavigationController stack)
			return;

		PageHost? leaving = transition?.GetViewControllerForKey(UITransitionContext.FromViewControllerKey) as PageHost;
		bool closesKeyboard = leaving is { Page.PageKeyboardShown: true };

		// a back button pops right away, so the sheet can animate with it; an interactive back
		// gesture would resize the sheet under the finger, which reads as a second animation.
		// Defer that case until the gesture has committed and the pop has settled.
		//
		// The sheet can't resize cleanly before the keyboard is gone, so a back button waits for that as well.
		if (transition is not IUIViewControllerTransitionCoordinator interactive
			|| (!interactive.InitiallyInteractive && !closesKeyboard))
		{
			DeferredContentDetents.Remove(stack);
			PendingDetentPages.Remove(stack);
			PendingDetentPages.Add(stack, this);

			// Growing has to start before the pop gives this page its frame, or the page keeps the
			// shorter page's height while the card grows past it, leaving the card see-through
			// beneath it. Shrinking waits for the pop to run, so this taller page still fills the
			// card while it closes.
			if (stack.SheetPresentationController is UISheetPresentationController sheet
				&& OutgrowsSheet(stack, out _))
			{
				ResizeSheet(stack, sheet);
				return;
			}

			ContentMeasureInvalidated();
			return;
		}

		DeferredContentDetents.Remove(stack);
		DeferredContentDetents.Add(stack, DeferredDetentMarker);

		NSObject? hold = HoldSheet(stack, leaving, closesKeyboard);
		bool started = false;

		void StartResize()
		{
			if (started)
				return;

			started = true;
			hold?.Dispose();
			DeferredContentDetents.Remove(stack);
			PendingDetentPages.Remove(stack);
			PendingDetentPages.Add(stack, this);
			ReleaseSheet(stack);

			if (stack.SheetPresentationController is UISheetPresentationController sheet
				&& OutgrowsSheet(stack, out double height))
			{
				FillSheet(leaving, height);
				leaving?.FillSheet(this, height);
				ResizeSheet(stack, sheet);
				return;
			}

			ContentMeasureInvalidated();
		}

		// registered after the hold's observer, so the sheet is back at the height showing by then
		NSObject? closing = interactive.InitiallyInteractive
			? null
			: UIKeyboard.Notifications.ObserveWillHide((_, _) => StartResize());

		// the finger has left the screen: the gesture has committed and the pop is now animating
		// to completion, so start the height animation alongside the remainder of the transition
		interactive.NotifyWhenInteractionChanges(context =>
		{
			if (!context.IsInteractive && !context.IsCancelled)
				StartResize();
		});

		bool scheduled = interactive.AnimateAlongsideTransition(
			_ =>
			{
				// a taller page runs past the card's edge instead of being cut off above it
				if (hold is null && OutgrowsSheet(stack, out double height))
					FillSheet(leaving, height);
			},
			context =>
			{
				hold?.Dispose();
				closing?.Dispose();
				filledHeight = 0;

				if (leaving is not null)
					leaving.filledHeight = 0;

				if (context.IsCancelled)
				{
					DeferredContentDetents.Remove(stack);
					PendingDetentPages.Remove(stack);
					ReleaseSheet(stack);
					(stack.TopViewController as PageHost)?.ContentMeasureInvalidated();

					return;
				}

				StartResize();
			});

		if (!scheduled)
		{
			closing?.Dispose();
			DeferredContentDetents.Remove(stack);
			StartResize();
		}
	}

	// Holds the sheet at the height showing while a finger drags the page back. The keyboard adds its height to the
	// sheet and takes it back as soon as the gesture starts, so with one up the hold has to wait until it's gone; the
	// returned observer does that.
	NSObject? HoldSheet(
		UINavigationController stack,
		PageHost? leaving,
		bool closesKeyboard)
	{
		if (stack.View is not UIView wrapper
			|| stack.ViewControllers is not [PageHost anchor, ..]
			|| stack.SheetPresentationController is not UISheetPresentationController sheet)
			return null;

		double height = wrapper.Bounds.Height - (wrapper.Window?.SafeAreaInsets.Bottom ?? 0);

		if (!closesKeyboard || leaving is null)
		{
			anchor.HeldContentHeight = height;
			return null;
		}

		// the sheet's own observer is older, so it has reacted to the keyboard by the time this runs
		return UIKeyboard.Notifications.ObserveWillHide((_, _) =>
		{
			anchor.HeldContentHeight = height;

			UIView.PerformWithoutAnimation(() =>
			{
				if (OperatingSystem.IsIOSVersionAtLeast(16))
				{
					sheet.InvalidateDetents();
					sheet.ContainerView?.SetNeedsLayout();
					sheet.ContainerView?.LayoutIfNeeded();
				}
				else
					Navigator.RefreshSystemDetents(stack, sheet, layoutNow: true, animated: false);
			});

			// The keyboard's own collapse is already running, and UIKit puts every view in it at the collapsed height
			// once the finger lifts. Takes them out, except the ones that slide sideways with the finger.
			foreach (PageHost page in new[] { this, leaving })
			{
				StopResizing(page.View!, true);

				for (UIView? view = page.View!.Superview; view is not null && !ReferenceEquals(view, sheet.ContainerView); view = view.Superview)
					StopResizing(view, false);
			}

			OutgrowsSheet(stack, out double needed);
			FillSheet(leaving, Math.Max(needed, wrapper.Bounds.Height));
			leaving.FillSheet(this, wrapper.Bounds.Height);
		});
	}

	static void StopResizing(
		UIView view,
		bool subviews)
	{
		CALayer layer = view.Layer;
		bool slides = layer.AnimationKeys?.Any(key =>
			layer.AnimationForKey(key) is CABasicAnimation { KeyPath: "position", From: NSValue from }
			&& Math.Abs(from.CGPointValue.X) > 0.5) is true;

		if (!slides)
			layer.RemoveAllAnimations();

		if (!subviews)
			return;

		foreach (UIView child in view.Subviews)
			StopResizing(child, true);
	}

	static void ReleaseSheet(
		UINavigationController stack)
	{
		if (stack.ViewControllers is [PageHost anchor, ..])
			anchor.HeldContentHeight = null;
	}

	// A back gesture holds both pages in views that keep the starting height until the pop settles, which cuts this
	// page off and leaves the growing card empty beneath it. At its final height the card reveals the page instead.
	void FillSheet(
		PageHost? other,
		double height)
	{
		if (other?.View is not UIView otherView)
			return;

		filledHeight = height;

		UIView.PerformWithoutAnimation(() =>
		{
			// only what's inside the view that slides with the finger: UIKit puts that one back where it planned to
			for (UIView view = View!; view.Superview is UIView parent && !otherView.IsDescendantOfView(parent); view = parent)
			{
				nfloat previous = view.Frame.Height;

				foreach (UIView sibling in parent.Subviews)
				{
					if (ReferenceEquals(sibling, view) || sibling.Frame.Height == previous)
						sibling.Frame = new(sibling.Frame.X, sibling.Frame.Y, sibling.Frame.Width, height);
				}
			}

			View!.SetNeedsLayout();
			View.LayoutIfNeeded();
		});
	}

	// whether this page needs a taller content sheet than the one showing, and how tall
	bool OutgrowsSheet(
		UINavigationController stack,
		out double height)
	{
		height = 0;

		if (stack.View is not UIView wrapper
			|| stack.ViewControllers is not [PageHost anchor, ..])
			return false;

		// before iOS 16 only sheets on the private height detents follow their content
		double maximum = OperatingSystem.IsIOSVersionAtLeast(16)
			? anchor.MaximumDetentValue
			: anchor.SheetDetents is null ? 0 : Navigator.SheetMaximum();

		if (maximum <= 0)
			return false;

		height = MeasureContent(maximum, anchor) + wrapper.SafeAreaInsets.Bottom;
		return height > wrapper.Bounds.Height + 0.5;
	}

	void SyncHostToSheet()
	{
		// a push or pop keeps this view at its pre-transition size until it commits; matching the
		// wrapper here lets the page fill the sheet while the transition still runs, clipped by
		// the card instead of leaving a gap
		if (View is not UIView view
			|| NavigationController?.View is not UIView wrapper)
			return;

		nfloat height = (nfloat)Math.Max(wrapper.Bounds.Height, filledHeight);

		if (view.Bounds.Width == wrapper.Bounds.Width && view.Bounds.Height == height)
			return;

		view.Frame = new(
			view.Frame.X,
			view.Frame.Y,
			wrapper.Bounds.Width,
			height);
	}

	internal double MeasureContent(
		double maximum) =>
		MeasureContent(maximum, this);

	internal double MeasureContent(
		double maximum,
		PageHost chromeHost)
	{
		if (Page is not ContentView page || View is not UIView view)
			return maximum;

		double width = view.Bounds.Width - page.PageExtraInsets.Horizontal;

		Size desired = page.MeasurePageContent(new(Math.Max(0, width), maximum));

		double height = desired.Height + chromeHost.SheetChromeHeight(page);

		// the system adds the bottom safe area to every detent itself
		double detent = height - chromeHost.SheetBottomSafeArea();

		// except for detents up to 100 from iOS 26 on
		if (OperatingSystem.IsIOSVersionAtLeast(26))
			detent = Math.Max(detent, Math.Min(height, 101));

		return detent;
	}

	internal Size MeasurePopover(
		Size defaultMaximum)
	{
		if (Page is not ContentView page)
			return defaultMaximum;

		(double minWidth, double maxWidth) = SizeBounds(
			page.Width,
			page.MinWidth,
			page.MaxWidth,
			defaultMaximum.Width);
		(double minHeight, double maxHeight) = SizeBounds(
			page.Height,
			page.MinHeight,
			page.MaxHeight,
			defaultMaximum.Height);

		Thickness extra = page.PageExtraInsets;
		double chrome = page.HidesNavigationBar
			? extra.Vertical
			: ChromeHeight(page);

		Size available = new(
			Math.Max(0, maxWidth - extra.Horizontal),
			Math.Max(0, maxHeight - chrome));
		Size desired = page.MeasurePageContent(available);

		return new(
			Math.Clamp(desired.Width + extra.Horizontal, minWidth, maxWidth),
			Math.Clamp(desired.Height + chrome, minHeight, maxHeight));
	}

	internal void ConfigurePopover(
		Size maximum)
	{
		popoverMaximum = maximum;
		sizesToPopover = true;
	}

	// The popover arrow sits in the host's safe area on iOS 18. Keep the page content
	// clear of the arrow even when the page opted out of safe-area edges.
	void UpdatePopoverInsets(
		UIEdgeInsets safe)
	{
		if (NavigationController?.PopoverPresentationController is not UIPopoverPresentationController popover)
		{
			Page!.PopoverInsets = Thickness.Zero;
			return;
		}

		SafeAreaEdges edges = Page!.SafeAreaEdges;
		Page.PopoverInsets = popover.ArrowDirection switch
		{
			UIPopoverArrowDirection.Up when !edges.HasFlag(SafeAreaEdges.Top) =>
				new Thickness(0, safe.Top, 0, 0),
			UIPopoverArrowDirection.Down when !edges.HasFlag(SafeAreaEdges.Bottom) =>
				new Thickness(0, 0, 0, safe.Bottom),
			UIPopoverArrowDirection.Left when !edges.HasFlag(SafeAreaEdges.Leading) =>
				new Thickness(safe.Left, 0, 0, 0),
			UIPopoverArrowDirection.Right when !edges.HasFlag(SafeAreaEdges.Trailing) =>
				new Thickness(0, 0, safe.Right, 0),
			_ => Thickness.Zero
		};
	}

	// UIKit adds the popover's safe area to the host after presentation, but not to the
	// pre-presentation preferred size. Re-measure once the safe area is known so the
	// content fills the popover on every OS version.
	void UpdatePopoverSize()
	{
		if (!sizesToPopover
			|| NavigationController is not UINavigationController navigation)
			return;

		UIEdgeInsets safe = View?.SafeAreaInsets ?? UIEdgeInsets.Zero;
		double insets = Math.Max(0, safe.Top) + Math.Max(0, safe.Bottom);
		Size content = MeasurePopover(popoverMaximum);
		CGSize target = new(content.Width, Math.Max(1, content.Height - insets));

		if (Math.Abs(navigation.PreferredContentSize.Width - target.Width) < 0.5
			&& Math.Abs(navigation.PreferredContentSize.Height - target.Height) < 0.5)
			return;

		navigation.PreferredContentSize = target;
	}

	static (double Min, double Max) SizeBounds(
		double explicitLength,
		double minimum,
		double maximum,
		double fallback)
	{
		if (double.IsNaN(minimum))
			minimum = 0;

		double resolvedMax = double.IsFinite(maximum) ? maximum : fallback;
		double low = double.IsNaN(explicitLength) ? 0 : explicitLength;
		double high = double.IsNaN(explicitLength) ? double.PositiveInfinity : explicitLength;

		double min = Math.Max(Math.Min(low, resolvedMax), minimum);
		double max = Math.Max(Math.Min(high, resolvedMax), minimum);

		return (Math.Max(1, min), Math.Max(1, max));
	}

	double ChromeHeight(
		ContentView page) =>
		TopChromeHeight(page) + BottomChromeHeight(page);

	// the keyboard covers the bottom chrome, so a sheet above it doesn't need the room
	double SheetChromeHeight(
		ContentView page) =>
		TopChromeHeight(page) + (page.PageKeyboardShown ? 0 : BottomChromeHeight(page));

	double TopChromeHeight(
		ContentView page)
	{
		if (NavigationController is not UINavigationController navigation
			|| navigation.NavigationBarHidden
			|| !page.SafeAreaEdges.HasFlag(SafeAreaEdges.Top))
			return 0;

		double top = Math.Max(View?.SafeAreaInsets.Top ?? 0, page.PageExtraInsets.Top);

		return Math.Max(top, navigation.NavigationBar.Bounds.Height);
	}

	double BottomChromeHeight(
		ContentView page)
	{
		if (NavigationController is not UINavigationController navigation
			|| !page.SafeAreaEdges.HasFlag(SafeAreaEdges.Bottom))
			return 0;

		double toolbar = navigation.ToolbarHidden ? 0 : navigation.Toolbar.Bounds.Height;
		double bottom = Math.Max(View?.SafeAreaInsets.Bottom ?? 0, page.PageExtraInsets.Bottom);

		return Math.Max(bottom, toolbar);
	}

	double SheetBottomSafeArea()
	{
		if (NavigationController?.View is not UIView wrapper)
			return 0;

		if (wrapper.Window is not null)
			return wrapper.SafeAreaInsets.Bottom;

		// a sheet that isn't presented yet reports no safe area; on iPhone it will sit on the bottom edge
		return UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Phone
			? KeyWindow.Current?.SafeAreaInsets.Bottom ?? 0
			: 0;
	}


	// ReSharper disable once UnusedMember.Local
	// ReSharper disable once UnusedParameter.Local
	[Export("contentSizeChanged:")]
	void ContentSizeChanged(
		NSNotification notification) =>
		// labels adopt the new text size after this notification; re-measure once they have
		CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
		{
			Page?.InvalidateSubtree();
			View?.SetNeedsLayout();

			// a covered page's labels keep the old text size until they are back in a window
			textSizeOutdated = View?.Window is null;
		});

	// ReSharper disable once UnusedMember.Local
	[Export("keyboardFrameChanged:")]
	void KeyboardFrameChanged(
		NSNotification notification) =>
		ApplyKeyboard(notification, hiding: false);

	// ReSharper disable once UnusedMember.Local
	[Export("keyboardHidden:")]
	void KeyboardHidden(
		NSNotification notification) =>
		ApplyKeyboard(notification, hiding: true);


	void InstallPage()
	{
		if (Page is not ContentView page)
			return;

		RemoveNavigationAccessory();
		RestoreTopScrollEdgeStyle();
		ApplyChrome(page);

		UIView native = page.Realize();
		View? scrollingView = FindScrolling(page);
		SafeAreaEdges ignored = scrollingView?.IgnoresSafeArea ?? SafeAreaEdges.None;
		// A primary scroll view may be wrapped by an overlay instead of being the page's direct
		// content. Explicitly bleeding through both bars carries the same system-inset intent.
		bool scrollBleedsUnderBars = ReferenceEquals(page.AutomaticScrollBleed, scrollingView)
			|| (ignored.HasFlag(SafeAreaEdges.Top) && ignored.HasFlag(SafeAreaEdges.Bottom));
		usesSystemScrollInsets = page.ScrollsUnderBars
			&& page.SafeAreaEdges == SafeAreaEdges.All
			&& scrollBleedsUnderBars
			&& scrollingView is ISystemInsetScroll scrolling
			&& scrolling.UseSystemContentInsets();

		View!.AddSubview(native);

		UIScrollView? scroll = scrollingView?.Native as UIScrollView;
		if (scroll is not null)
			SetContentScrollView(scroll, NSDirectionalRectEdge.Top | NSDirectionalRectEdge.Bottom);

		ApplyTopScrollEdgeStyle(page, scroll);
		InstallNavigationAccessory(page, scroll);
	}

	internal void NavigationAccessoryChanged()
	{
		if (!IsViewLoaded || Page is not ContentView page)
			return;

		RemoveNavigationAccessory();
		UIScrollView? scroll = FindScrolling(page)?.Native as UIScrollView;
		ApplyTopScrollEdgeStyle(page, scroll);
		InstallNavigationAccessory(page, scroll);
		ApplyNavigationBarMinimization(page);
		ApplyBarAppearance(page);
		SetNavigationAccessoryActive(
			ReferenceEquals(NavigationController?.TopViewController, this)
			&& !page.HidesNavigationBar);

		View?.SetNeedsLayout();
		NavigationController?.NavigationBar.SetNeedsLayout();
	}

	void InstallNavigationAccessory(
		ContentView page,
		UIScrollView? scrollView)
	{
		if (page.NavigationAccessory is not View accessory
			|| View is not UIView controllerView
			|| NavigationController is not UINavigationController navigation
			|| page.HidesNavigationBar)
			return;

		UINavigationBar navigationBar = navigation.NavigationBar;
		hostedNavigationAccessory = accessory;
		navigationAccessoryBaseInset = AdditionalSafeAreaInsets.Top;

		navigationAccessoryHost = new()
		{
			AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleTopMargin,
			ClipsToBounds = false,
			Hidden = true,
			UserInteractionEnabled = false
		};
		navigationAccessoryScrollOffset = scrollView is null
			? 0
			: scrollView.ContentOffset.Y + scrollView.AdjustedContentInset.Top;

		if (OperatingSystem.IsIOSVersionAtLeast(26))
		{
			if (scrollView is not null)
				ApplyNavigationAccessoryScrollEdgeInteraction(scrollView);
		}
		else
		{
			navigationAccessoryMaterial = new(
				UIBlurEffect.FromStyle(UIBlurEffectStyle.SystemChromeMaterial))
			{
				Alpha = 0,
				AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
				Hidden = true,
				UserInteractionEnabled = false
			};
			// UINavigationBar may reorder its private content views after layout.
			navigationAccessoryMaterial.Layer.ZPosition = -1;
			navigationBar.InsertSubview(navigationAccessoryMaterial, 0);

			if (scrollView is INavigationAccessoryScrollSource source)
			{
				navigationAccessoryScrollSource = source;
				source.ScrollOffsetChanged += UpdateNavigationAccessoryMaterial;
			}
		}

		navigationAccessoryContent = new()
		{
			AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,
			UserInteractionEnabled = false
		};
		navigationAccessoryContent.AddSubview(accessory.Realize());
		navigationAccessoryHost.AddSubview(navigationAccessoryContent);
		navigationBar.AddSubview(navigationAccessoryHost);
		SetNavigationAccessoryActive(
			ReferenceEquals(navigation.TopViewController, this)
			&& !navigation.NavigationBarHidden);

		controllerView.SetNeedsLayout();
		navigationBar.SetNeedsLayout();
	}

	void RemoveNavigationAccessory()
	{
		if (navigationAccessoryHost is null && hostedNavigationAccessory is null)
			return;

		if (navigationAccessoryScrollEdge is not null)
		{
			navigationAccessoryHost?.RemoveInteraction(navigationAccessoryScrollEdge);
			navigationAccessoryScrollEdge.Dispose();
			navigationAccessoryScrollEdge = null;
		}
		if (navigationAccessoryScrollSource is not null)
			navigationAccessoryScrollSource.ScrollOffsetChanged -= UpdateNavigationAccessoryMaterial;
		navigationAccessoryScrollSource = null;

		hostedNavigationAccessory?.Unrealize();
		hostedNavigationAccessory = null;

		navigationAccessoryContent?.RemoveFromSuperview();
		navigationAccessoryContent?.Dispose();
		navigationAccessoryContent = null;

		navigationAccessoryMaterial?.RemoveFromSuperview();
		navigationAccessoryMaterial?.Dispose();
		navigationAccessoryMaterial = null;

		navigationAccessoryHost?.RemoveFromSuperview();
		navigationAccessoryHost?.Dispose();
		navigationAccessoryHost = null;
		navigationAccessoryHeight = 0;
		navigationAccessoryScrollOffset = 0;

		UIEdgeInsets additional = AdditionalSafeAreaInsets;
		additional.Top = navigationAccessoryBaseInset;
		AdditionalSafeAreaInsets = additional;
	}

	internal void ApplyTopScrollEdgeStyle(
		ContentView page)
	{
		if (!IsViewLoaded)
			return;

		ApplyTopScrollEdgeStyle(page, FindScrolling(page)?.Native as UIScrollView);
	}

	void ApplyTopScrollEdgeStyle(
		ContentView page,
		UIScrollView? scrollView)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(26))
			return;

		// every edge-effect API below is iOS 26+, guarded by the return above
#pragma warning disable CA1416
		if (!ReferenceEquals(topScrollEdgeScrollView, scrollView))
		{
			RestoreTopScrollEdgeStyle();
			topScrollEdgeScrollView = scrollView;
			previousTopScrollEdgeStyle = scrollView?.TopEdgeEffect.Style;
			previousTopScrollEdgeHidden = scrollView?.TopEdgeEffect.Hidden;
		}

		if (scrollView is null)
			return;

		// vertical bars deliberately have no scroll-edge effect. Forcing one leaves a blur
		// strip that stops at the control bar instead of following the vertical chrome.
		if (CurrentVerticalBarEdge() is not UIVerticalBarEdge.Unspecified && IsVerticalNavigationBar())
		{
			if (!topScrollEdgeHidden)
			{
				previousTopScrollEdgeHidden ??= scrollView.TopEdgeEffect.Hidden;
				topScrollEdgeHidden = true;
			}

			scrollView.TopEdgeEffect.Hidden = true;
			return;
		}

		if (topScrollEdgeHidden)
		{
			scrollView.TopEdgeEffect.Hidden = previousTopScrollEdgeHidden ?? false;
			topScrollEdgeHidden = false;
			previousTopScrollEdgeHidden = null;
		}

		ScrollEdgeStyle effective = page.TopScrollEdgeStyle
			?? SkeleApplication.Current?.Theme.TopScrollEdgeStyle
			?? ScrollEdgeStyle.Automatic;

		UIScrollEdgeEffectStyle style = effective switch
		{
			ScrollEdgeStyle.Soft => UIScrollEdgeEffectStyle.SoftStyle,
			ScrollEdgeStyle.Hard => UIScrollEdgeEffectStyle.HardStyle,
			_ => UIScrollEdgeEffectStyle.AutomaticStyle
		};

		appliedTopScrollEdgeStyle = style;
		scrollView.TopEdgeEffect.Style = style;

		ApplyNavigationAccessoryScrollEdgeInteraction(scrollView);
#pragma warning restore CA1416
	}

	void RestoreTopScrollEdgeStyle()
	{
		if (OperatingSystem.IsIOSVersionAtLeast(26)
			&& topScrollEdgeScrollView is UIScrollView scrollView)
		{
			if (topScrollEdgeHidden)
				scrollView.TopEdgeEffect.Hidden = previousTopScrollEdgeHidden ?? false;

			if (previousTopScrollEdgeStyle is UIScrollEdgeEffectStyle previous
				&& appliedTopScrollEdgeStyle is UIScrollEdgeEffectStyle applied
				&& scrollView.TopEdgeEffect.Style.Equals(applied))
				scrollView.TopEdgeEffect.Style = previous;
		}

		topScrollEdgeScrollView = null;
		previousTopScrollEdgeStyle = null;
		appliedTopScrollEdgeStyle = null;
		topScrollEdgeHidden = false;
		previousTopScrollEdgeHidden = null;
	}

	void ApplyNavigationAccessoryScrollEdgeInteraction(
		UIScrollView scrollView)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(26)
			|| navigationAccessoryHost is not UIView host)
			return;

		if (navigationAccessoryScrollEdge is not null)
			return;

		navigationAccessoryScrollEdge = new()
		{
			Edge = UIRectEdge.Top,
			ScrollView = scrollView
		};
		host.AddInteraction(navigationAccessoryScrollEdge);
	}

	void SetNavigationAccessoryActive(
		bool active)
	{
		if (navigationAccessoryHost is not UIView host)
			return;

		host.Alpha = 1;
		host.Transform = CGAffineTransform.MakeIdentity();
		if (navigationAccessoryContent is UIView content)
		{
			content.Alpha = 1;
			content.Transform = CGAffineTransform.MakeIdentity();
		}
		host.Hidden = !active;
		if (navigationAccessoryMaterial is UIVisualEffectView material)
			material.Hidden = !active;

		if (!active || NavigationController?.NavigationBar is not UINavigationBar navigationBar)
			return;

		UpdateNavigationAccessoryMaterial(navigationAccessoryScrollOffset);
		navigationBar.BringSubviewToFront(host);
		View?.SetNeedsLayout();
		navigationBar.SetNeedsLayout();
	}

	void TransitionNavigationAccessory(
		bool active,
		bool animated)
	{
		if (navigationAccessoryHost is not UIView host
			|| navigationAccessoryContent is not UIView content)
			return;

		IUIViewControllerTransitionCoordinator? transition = animated
			? this.GetTransitionCoordinator()
			: null;
		if (transition is null)
		{
			SetNavigationAccessoryActive(active);
			return;
		}

		if (active)
		{
			SetNavigationAccessoryActive(true);
			content.Alpha = 0;
		}
		else if (host.Hidden)
		{
			return;
		}

		nfloat slide = 0;
		if (transition.PresentationStyle is UIModalPresentationStyle.None
			&& NavigationController is SkeleApplication.SkeleStack { Delegate: null } navigation)
		{
			bool pushes = active
				? IsMovingToParentViewController
				: !IsMovingFromParentViewController;
			nfloat forward = transition.ContainerView.Bounds.Width;
			if (navigation.NavigationBar.EffectiveUserInterfaceLayoutDirection
				is UIUserInterfaceLayoutDirection.RightToLeft)
				forward = -forward;
			slide = (active ? 1 : -1) * (pushes ? forward : -forward);

			if (active)
				content.Transform = CGAffineTransform.MakeTranslation(slide, 0);
		}

		bool scheduled = transition.AnimateAlongsideTransition(
			_ =>
			{
				content.Alpha = active ? 1 : 0;
				content.Transform = active
					? CGAffineTransform.MakeIdentity()
					: CGAffineTransform.MakeTranslation(slide, 0);
			},
			context =>
			{
				if (!ReferenceEquals(navigationAccessoryHost, host)
					|| !ReferenceEquals(navigationAccessoryContent, content))
					return;

				SetNavigationAccessoryActive(context.IsCancelled ? !active : active);
			});

		if (!scheduled)
			SetNavigationAccessoryActive(active);
	}

	void LayoutNavigationAccessory()
	{
		if (navigationAccessoryHost is not UIView host
			|| hostedNavigationAccessory is not View accessory
			|| View is not UIView controllerView
			|| NavigationController is not UINavigationController navigation
			|| navigation.NavigationBarHidden)
			return;

		UINavigationBar navigationBar = navigation.NavigationBar;

		UIEdgeInsets safe = controllerView.SafeAreaInsets;
		nfloat left = safe.Left > 0 ? safe.Left : 0;
		nfloat right = safe.Right > 0 ? safe.Right : 0;
		nfloat width = (nfloat)Math.Max(0, navigationBar.Bounds.Width - left - right);

		accessory.Measure(new((double)width, double.PositiveInfinity));
		nfloat height = (nfloat)Math.Max(0, accessory.DesiredSize.Height);

		if (Math.Abs((double)(height - navigationAccessoryHeight)) > 0.5)
		{
			navigationAccessoryHeight = height;
			UIEdgeInsets additional = AdditionalSafeAreaInsets;
			additional.Top = navigationAccessoryBaseInset + height;
			AdditionalSafeAreaInsets = additional;
		}

		host.Frame = new(left, navigationBar.Bounds.Height, width, navigationAccessoryHeight);
		if (navigationAccessoryContent is UIView content)
		{
			content.Bounds = new(0, 0, width, navigationAccessoryHeight);
			content.Center = new(width / 2, navigationAccessoryHeight / 2);
		}
		if (navigationAccessoryMaterial is UIVisualEffectView material)
		{
			CGRect barFrame = navigationBar.ConvertRectToView(navigationBar.Bounds, controllerView);
			nfloat materialTop = -barFrame.Y;
			material.Frame = new(
				left,
				materialTop,
				width,
				-materialTop + navigationBar.Bounds.Height + navigationAccessoryHeight);
			UpdateNavigationAccessoryMaterial(navigationAccessoryScrollOffset);
		}

		accessory.Arrange(new(0, 0, (double)width, (double)navigationAccessoryHeight));
		navigationBar.BringSubviewToFront(host);
	}

	void UpdateNavigationAccessoryMaterial(
		double offset)
	{
		navigationAccessoryScrollOffset = offset;
		if (navigationAccessoryMaterial is not UIVisualEffectView material)
			return;

		nfloat alpha = (nfloat)Math.Clamp(offset / 8, 0, 1);
		if (Math.Abs((double)(material.Alpha - alpha)) > 0.001)
			material.Alpha = alpha;
	}

	void Reload()
	{
		if (Page is not ContentView old
			|| !IsViewLoaded
			|| SkeleApplication.Current is not SkeleApplication app)
			return;

		ContentView fresh = app.RecreatePage(old);
		if (ReferenceEquals(fresh, old))
			return;

		DetachToolbarBindings(old);
		old.Unrealize();
		old.Host = null;

		Page = fresh;
		fresh.Host = this;

		UpdateSystemInsets();
		InstallPage();
		NavigationController?.SetNavigationBarHidden(fresh.HidesNavigationBar, false);
		ApplyLeaveGuard();
		ApplyBackButtonVisibility();

		View!.SetNeedsLayout();
	}

	UIBarButtonItem Bar(
		ToolbarAction item) =>
		item switch
		{
			ToolbarButton button => ButtonBar(button),
			ToolbarMenu menu => MenuBar(menu),
			_ => throw new InvalidOperationException($"Unsupported toolbar action '{item.GetType()}'.")
		};

	UIBarButtonItem ButtonBar(
		ToolbarButton item)
	{
		UIBarButtonItem native = toolbarNatives.GetValueOrDefault(item)
			?? new(UIAction.Create(
				item.TextValue ?? "",
				item.IconValue?.ResolveLocal(),
				null,
				_ =>
				{
					if (item.Command is ICommand command && command.CanExecute(item.CommandParameter))
						command.Execute(item.CommandParameter);
				}));

		native.Enabled = item.IsEnabledValue
			&& (item.Command?.CanExecute(item.CommandParameter) ?? true);
		ApplyAction(native, item);

		return native;
	}

	static UIColor? ResolveBarTint(
		ContentView? page,
		ToolbarAction? item = null)
	{
		if (item?.TintValue is { } itemTint)
			return itemTint.ToUIColor();

		if (page?.BarTintValue is { } pageTint)
			return pageTint.ToUIColor();

		// Liquid Glass toolbars default to a monochrome label color; accent is reserved
		// for prominent actions. Earlier versions keep the app tint.
		if (OperatingSystem.IsIOSVersionAtLeast(26) && item?.IsPrimaryValue is not true)
			return UIColor.Label;

		return SkeleApplication.Current?.Theme.Tint?.ToUIColor();
	}

	UIMenu BuildMenu(
		ToolbarMenu item)
	{
		UIAction[] entries = item.ActionsValue.ToNative();

		menuActions.AddRange(entries);

		return UIMenu.Create(entries);
	}

	static void ApplyVisibilityPriority(
		UIBarButtonItem native,
		ToolbarAction item)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(27))
			return;

		native.VisibilityPriority = item.VisibilityPriority switch
		{
			ToolbarVisibilityPriority.Low => UIBarButtonItemVisibilityPriority.Low,
			ToolbarVisibilityPriority.High => UIBarButtonItemVisibilityPriority.High,
			_ => UIBarButtonItemVisibilityPriority.Standard
		};
	}

	UIBarButtonItem MenuBar(
		ToolbarMenu item)
	{
		UIMenu menu = BuildMenu(item);

		UIBarButtonItem native = toolbarNatives.GetValueOrDefault(item)
			?? (item.IconValue is ImageSource icon
				? new(icon.ResolveLocal(), menu)
				: new(item.TextValue ?? "", menu));

		native.Menu = menu;
		native.Enabled = item.IsEnabledValue;
		ApplyAction(native, item);

		return native;
	}

	void ApplyAction(
		UIBarButtonItem native,
		ToolbarAction item)
	{
		if (item.IsPrimaryValue)
			native.Style = UIBarButtonItemStyle.Done;

		ApplyVisibilityPriority(native, item);
		toolbarNatives[item] = native;
		nativeToolbarItems[native] = item;
		native.TintColor = ResolveBarTint(Page, item);
	}

	void ApplyChrome(
		ContentView page)
	{
		// ContentView owns the visible page fill; the controller must not introduce another background.
		View!.BackgroundColor = UIColor.Clear;

		NavigationItem.Title = page.Title.Value;
		NavigationItem.Prompt = page.Prompt.Value;
		NavigationItem.BackButtonTitle = page.BackButtonTitleValue;
		NavigationItem.BackButtonDisplayMode = page.BackButtonStyle switch
		{
			BackButtonStyle.Generic => UINavigationItemBackButtonDisplayMode.Generic,
			BackButtonStyle.Minimal => UINavigationItemBackButtonDisplayMode.Minimal,
			_ => UINavigationItemBackButtonDisplayMode.Default
		};

		ApplyTitleStyle(page);
		ApplyNavigationBarMinimization(page);

		ApplyBarAppearance(page);

		ApplyToolbar(page);
		ApplySearch(page);
	}

	internal void ApplyNavigationBarMinimization(
		ContentView page)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(27))
			return;

		bool accessory = page.NavigationAccessory is not null;
		bool defaults = page.NavigationBarMinimizeBehavior is NavigationBarMinimize.Automatic
			&& page.NavigationBarMinimizeSafeAreaAdjustment is NavigationBarMinimizeSafeArea.Automatic
			&& page.NavigationBarMinimizeRestorationBehavior is NavigationBarMinimizeRestore.Automatic;

		// Assigning a configuration flips the bar into UIKit's minimization machinery even when
		// it says Never, and on iOS 27 that stalls the tab sidebar morph. Pages at their defaults
		// keep the system state they were born with; vertical bars already default to minimizing.
		if (defaults && !accessory)
		{
			if (!hasCustomNavigationBarMinimization)
				return;

			// the binding does not accept null here. reset to the system-chosen configuration.
			NavigationItem.NavigationBarMinimization = new()
			{
				MinimizationBehavior = UIBarMinimizationBehavior.Automatic,
				SafeAreaAdjustment = UIBarMinimizationSafeAreaAdjustment.Automatic,
				RestorationBehavior = UIBarMinimizationRestorationBehavior.Automatic
			};
			hasCustomNavigationBarMinimization = false;
			NavigationController?.NavigationBar.SetNeedsLayout();
			return;
		}

		NavigationItem.NavigationBarMinimization = new()
		{
			MinimizationBehavior = page.EffectiveNavigationBarMinimizeBehavior switch
			{
				NavigationBarMinimize.Automatic => UIBarMinimizationBehavior.Automatic,
				NavigationBarMinimize.OnScrollDown => UIBarMinimizationBehavior.OnScrollDown,
				NavigationBarMinimize.OnScrollUp => UIBarMinimizationBehavior.OnScrollUp,
				_ => UIBarMinimizationBehavior.Never
			},
			SafeAreaAdjustment = page.NavigationBarMinimizeSafeAreaAdjustment switch
			{
				NavigationBarMinimizeSafeArea.Enabled => UIBarMinimizationSafeAreaAdjustment.Enabled,
				NavigationBarMinimizeSafeArea.Disabled => UIBarMinimizationSafeAreaAdjustment.Disabled,
				_ => UIBarMinimizationSafeAreaAdjustment.Automatic
			},
			RestorationBehavior = page.NavigationBarMinimizeRestorationBehavior switch
			{
				NavigationBarMinimizeRestore.AtScrollEdge => UIBarMinimizationRestorationBehavior.AtScrollEdge,
				_ => UIBarMinimizationRestorationBehavior.Automatic
			}
		};
		hasCustomNavigationBarMinimization = true;

		NavigationController?.NavigationBar.SetNeedsLayout();
	}

	void ApplyTitleStyle(
		ContentView page)
	{
		TitleStyle effective = page.NavigationTitleStyle
			?? SkeleApplication.Current?.Theme.NavigationTitleStyle
			?? TitleStyle.Inline;

		bool large = effective is TitleStyle.Large;

		NavigationItem.LargeTitleDisplayMode = large
			? UINavigationItemLargeTitleDisplayMode.Always
			: UINavigationItemLargeTitleDisplayMode.Never;

		// the stack-wide preference gates large titles: lift it when a page needs them, but never
		// lower it again. Inline pages opt out per-item through the display mode above, and
		// flipping the gate while a container resizes (sidebar toggle, split collapse) makes the
		// large title jump and only settle once the transition finishes.
		if (large
			&& NavigationController is UINavigationController navigation
			&& !navigation.NavigationBar.PrefersLargeTitles)
			navigation.NavigationBar.PrefersLargeTitles = true;
	}

	internal void ApplyTitleStyleChange()
	{
		if (!IsViewLoaded || Page is not ContentView page)
			return;

		ApplyTitleStyle(page);

		NavigationController?.View?.SetNeedsLayout();
		NavigationController?.NavigationBar.SetNeedsLayout();
		NavigationController?.View?.LayoutIfNeeded();
		NavigationController?.NavigationBar.LayoutIfNeeded();

		if (page.NavigationAccessory is not null)
			LayoutNavigationAccessory();
		else
		{
			View?.SetNeedsLayout();
			View?.LayoutIfNeeded();
		}
	}

	void ApplyBarAppearance(
		ContentView page)
	{
		static UINavigationBarAppearance Transparent()
		{
			UINavigationBarAppearance appearance = new();
			appearance.ConfigureWithTransparentBackground();

			return appearance;
		}

		UINavigationBar? bar = NavigationController?.NavigationBar;
		bool continuousAccessory = page.NavigationAccessory is not null
			&& !OperatingSystem.IsIOSVersionAtLeast(26);
		UINavigationBarAppearance standard = continuousAccessory
			? Transparent()
			: bar?.StandardAppearance.Copy() as UINavigationBarAppearance ?? new();
		UINavigationBarAppearance edge = continuousAccessory
			? Transparent()
			: page.ScrollsUnderBars
				? bar?.ScrollEdgeAppearance?.Copy() as UINavigationBarAppearance ?? Transparent()
				: standard.Copy() as UINavigationBarAppearance ?? new();

		UIStringAttributes titleAttributes = new()
		{
			ForegroundColor = page.TitleColorValue?.ToUIColor() ?? UIColor.Label
		};
		standard.TitleTextAttributes = titleAttributes;
		edge.TitleTextAttributes = titleAttributes;

		UIStringAttributes largeTitleAttributes = new()
		{
			ForegroundColor = page.LargeTitleColorValue?.ToUIColor() ?? UIColor.Label
		};
		standard.LargeTitleTextAttributes = largeTitleAttributes;
		edge.LargeTitleTextAttributes = largeTitleAttributes;

		NavigationItem.StandardAppearance = standard;
		NavigationItem.ScrollEdgeAppearance = edge;
		NavigationItem.CompactAppearance = standard.Copy() as UINavigationBarAppearance ?? standard;
		NavigationItem.CompactScrollEdgeAppearance = edge.Copy() as UINavigationBarAppearance ?? edge;
	}

	void ApplyNavigationTint(
		ContentView page)
	{
		if (NavigationController?.NavigationBar is UINavigationBar bar)
			bar.TintColor = ResolveBarTint(page);
	}

	internal void ApplyBindableChrome(
		ContentView page)
	{
		if (!IsViewLoaded)
			return;

		NavigationItem.BackButtonTitle = page.BackButtonTitleValue;
		ApplyBarAppearance(page);
		ApplyToolbarTint(page);

		if (ReferenceEquals(NavigationController?.TopViewController, this))
		{
			ApplyNavigationTint(page);
			SetNeedsStatusBarAppearanceUpdate();
		}
	}

	void ApplyThemeChange()
	{
		if (Page is not ContentView page)
			return;

		page.ReapplyVisuals();

		if (!IsViewLoaded)
			return;

		ApplyBarAppearance(page);

		if (!ReferenceEquals(NavigationController?.TopViewController, this))
			return;

		ApplyNavigationTint(page);
		ApplyToolbarTint(page);
		SetNeedsStatusBarAppearanceUpdate();

		NavigationController?.NavigationBar.SetNeedsLayout();
		NavigationController?.NavigationBar.LayoutIfNeeded();
	}

	void ApplyKeyboard(
		NSNotification notification,
		bool hiding)
	{
		// every page, scrolling or not, drops its bottom minimum while the keyboard is up
		if (Page is not null && View?.Window is not null && Page.PageKeyboardShown == hiding)
		{
			Page.UpdatePageKeyboardShown(!hiding);

			UIView.Animate(UIKeyboard.AnimationDurationFromNotification(notification), () =>
			{
				View.SetNeedsLayout();
				View.LayoutIfNeeded();
			});
		}

		if (Page is null || !Page.IsRealized || Page.Native.Subviews.FirstOrDefault() is UIScrollView || View?.Window is null)
			return;

		keyboardFocus = hiding ? null : FirstResponder(Page.Native);

		nfloat cover = 0;
		if (!hiding)
		{
			CGRect keyboard = UIKeyboard.FrameEndFromNotification(notification);
			CGRect pageInWindow = View.ConvertRectToView(View.Bounds, null);
			double bottom = Math.Max((double)View.SafeAreaInsets.Bottom, Page.PageExtraInsets.Bottom);

			cover = (nfloat)Math.Max(0, pageInWindow.GetMaxY() - keyboard.GetMinY() - bottom);
		}

		if (cover == keyboardCover)
			return;

		keyboardCover = cover;

		double duration = UIKeyboard.AnimationDurationFromNotification(notification);
		UIView.Animate(duration, () =>
		{
			View.SetNeedsLayout();
			View.LayoutIfNeeded();
		});
	}

	void ObserveToolbar(
		ContentView page)
	{
		foreach (ToolbarItem item in observedItems)
			item.Changed -= OnToolbarItemChanged;

		observedItems.Clear();
		DetachToolbarCommands();

		foreach (ToolbarItem entry in page.ToolbarItems.Concat(page.BottomToolbarItems))
			Observe(entry);

		foreach (ToolbarAction item in toolbarNatives.Keys.Except(observedItems.OfType<ToolbarAction>()).ToArray())
			toolbarNatives.Remove(item);


		void Observe(
			ToolbarItem item)
		{
			item.AttachBindings(page.BindingContext);

			item.Changed += OnToolbarItemChanged;
			observedItems.Add(item);

			if (item is ToolbarButton { Command: ICommand command }
				&& !observedToolbarCommands.Contains(command))
			{
				observedToolbarCommands.Add(command);
				command.CanExecuteChanged += OnToolbarCommandCanExecuteChanged;
			}

			if (item is ToolbarGroup group)
			{
				foreach (ToolbarAction action in group.Items)
					Observe(action);
			}
		}
	}

	void DetachToolbarCommands()
	{
		foreach (ICommand command in observedToolbarCommands)
			command.CanExecuteChanged -= OnToolbarCommandCanExecuteChanged;

		observedToolbarCommands.Clear();
	}

	void OnToolbarCommandCanExecuteChanged(
		object? sender,
		EventArgs e) =>
		MainThread.Post(ApplyToolbarCommandStates);

	void ApplyToolbarCommandStates()
	{
		foreach ((UIBarButtonItem native, ToolbarAction item) in nativeToolbarItems)
		{
			if (item is ToolbarButton button)
			{
				native.Enabled = button.IsEnabledValue
					&& (button.Command?.CanExecute(button.CommandParameter) ?? true);
			}
		}
	}

	void DetachToolbarBindings(
		ContentView page)
	{
		DetachToolbarCommands();

		foreach (ToolbarItem entry in page.ToolbarItems.Concat(page.BottomToolbarItems))
		{
			entry.DetachBindings();

			if (entry is ToolbarGroup group)
			{
				foreach (ToolbarAction action in group.Items)
					action.DetachBindings();
			}
		}
	}

	void OnToolbarItemChanged(
		ToolbarItem item)
	{
		if (item is ToolbarAction action)
			toolbarNatives.Remove(action);

		if (Page is ContentView page)
			ApplyToolbar(page);
	}

	[SupportedOSPlatform("ios27.0")]
	UIBarButtonItemGroup SidebarRecoveryGroup() =>
		sidebarRecoveryGroup ??= new(
			[SkeleApplication.SidebarRecoveryItem()],
			null);

	internal void RefreshSidebarRecovery()
	{
		// the recovery item only exists on iOS 27
		if (!OperatingSystem.IsIOSVersionAtLeast(27) || !IsViewLoaded || sidebarRecoveryGroup is not UIBarButtonItemGroup recovery)
			return;

		recovery.Hidden = SkeleApplication.Current?.ShowsSidebarRecovery(this) is not true;
	}

	List<UIBarButtonItem> RenderEntry(
		ToolbarItem entry)
	{
		List<UIBarButtonItem> items = [];

		if (!entry.IsVisibleValue)
			return items;

		if (entry is ToolbarGroup group)
		{
			foreach (ToolbarAction action in group.Items)
			{
				if (action.IsVisibleValue)
					items.Add(Bar(action));
			}
		}
		else if (entry is ToolbarAction action && action.IsVisibleValue)
			items.Add(Bar(action));

		return items;
	}

	void ApplyToolbar(
		ContentView page)
	{
		menuActions.Clear();
		nativeToolbarItems.Clear();
		ObserveToolbar(page);

		// bar changes animate once the page is on screen; the first apply appears with the page
		bool animated = IsViewLoaded && View?.Window is not null;

		List<List<UIBarButtonItem>> leadingGroups = [];
		List<UIBarButtonItem> trailing = [];

		foreach (ToolbarItem entry in page.ToolbarItems)
		{
			List<UIBarButtonItem> items = RenderEntry(entry);
			if (items.Count == 0)
				continue;

			if (entry.Side is ToolbarSide.Leading)
			{
				leadingGroups.Add(items);
				continue;
			}

			// iOS 26 draws image items in shared glass groups; a zero-width space starts a new one
			if (OperatingSystem.IsIOSVersionAtLeast(26) && trailing.Count > 0)
				trailing.Add(UIBarButtonItem.CreateFixedSpaceItem());

			trailing.AddRange(items);
		}

		if (OperatingSystem.IsIOSVersionAtLeast(27))
		{
			UIBarButtonItemGroup recovery = SidebarRecoveryGroup();
			recovery.Hidden = SkeleApplication.Current?.ShowsSidebarRecovery(this) is not true;

			List<UIBarButtonItemGroup> groups = [recovery];
			foreach (List<UIBarButtonItem> items in leadingGroups)
				groups.Add(new([.. items], null));

			NavigationItem.LeadingItemGroups = [.. groups];
		}
		else
		{
			List<UIBarButtonItem> leading = ReplacesBackButton() ? [GuardedBackItem()] : [];
			foreach (List<UIBarButtonItem> items in leadingGroups)
			{
				if (OperatingSystem.IsIOSVersionAtLeast(26) && leading.Count > 0)
					leading.Add(UIBarButtonItem.CreateFixedSpaceItem());

				leading.AddRange(items);
			}

			NavigationItem.SetLeftBarButtonItems([.. leading], animated);
		}

		// leading items sit next to Back, they do not replace it
		NavigationItem.LeftItemsSupplementBackButton = true;
		NavigationItem.SetRightBarButtonItems([.. trailing], animated);

		if (page.BottomToolbarItems.Count == 0)
		{
			ApplyToolbarTint(page);
			return;
		}

		List<UIBarButtonItem> bottom = [];

		foreach (ToolbarItem entry in page.BottomToolbarItems)
		{
			List<UIBarButtonItem> items = RenderEntry(entry);
			if (items.Count == 0)
				continue;

			// flexible spaces spread the groups across the bar
			if (bottom.Count > 0)
				bottom.Add(new(UIBarButtonSystemItem.FlexibleSpace));

			bottom.AddRange(items);
		}

		SetToolbarItems([.. bottom], animated);
		ApplyToolbarTint(page);
	}

	void ApplyToolbarTint(
		ContentView page)
	{
		foreach ((UIBarButtonItem native, ToolbarAction item) in nativeToolbarItems)
			native.TintColor = ResolveBarTint(page, item);

		if (NavigationController?.Toolbar is not UIToolbar toolbar)
			return;

		toolbar.TintColor = ResolveBarTint(page);

		toolbar.SetNeedsLayout();
		toolbar.LayoutIfNeeded();
	}

	void ApplySearch(
		ContentView page)
	{
		if (page.SearchPlaceholderValue is not string placeholder)
			return;

		search = new((UIViewController?)null)
		{
			ObscuresBackgroundDuringPresentation = page.SearchObscuresBackground
		};

		search.SearchBar.Placeholder = placeholder;
		search.SearchBar.Text = page.SearchText.Value ?? string.Empty;
		search.SearchBar.TextChanged += (_, e) =>
		{
			if (page.HidesSearchScopesWhenEmpty)
				search.SearchBar.SetShowsScopeBar(!string.IsNullOrEmpty(e.SearchText), true);

			page.NotifySearch(e.SearchText);
		};
		search.SearchBar.SearchButtonClicked += (_, _) => page.NotifySearchSubmitted();
		search.SearchBar.SelectedScopeButtonIndexChanged += (_, e) => page.NotifySearchScope((int)e.SelectedScope);
		search.SearchBar.CancelButtonClicked += (_, _) =>
		{
			if (page.HidesSearchScopesWhenEmpty)
				search.SearchBar.SetShowsScopeBar(false, true);

			page.NotifySearchCanceled();
		};

		if (page.SearchScopeValues.Count > 0)
		{
			search.SearchBar.ScopeButtonTitles = [.. page.SearchScopeValues];
			search.SearchBar.SelectedScopeButtonIndex = page.SearchScopeIndex.Value;
			search.SearchBar.ScopeBarBackgroundImage = TransparentScopeBackground;

			if (page.HidesSearchScopesWhenEmpty)
			{
				search.SearchBar.ShowsScopeBar = !string.IsNullOrEmpty(page.SearchText.Value);

				if (OperatingSystem.IsIOSVersionAtLeast(16))
					search.ScopeBarActivation = UISearchControllerScopeBarActivation.Manual;
				else
					search.AutomaticallyShowsScopeBar = false;
			}
		}

		// iOS 15 has no placement choice and always stacks the bar below the title
		if (OperatingSystem.IsIOSVersionAtLeast(16))
			NavigationItem.PreferredSearchBarPlacement = UINavigationItemSearchBarPlacement.Stacked;

		if (OperatingSystem.IsIOSVersionAtLeast(26))
		{
			NavigationItem.SearchBarPlacementAllowsToolbarIntegration = false;
			NavigationItem.SearchBarPlacementAllowsExternalIntegration = false;
		}

		NavigationItem.SearchController = search;

		if (OperatingSystem.IsIOSVersionAtLeast(16))
			NavigationItem.PreferredSearchBarPlacement = UINavigationItemSearchBarPlacement.Stacked;
		NavigationItem.HidesSearchBarWhenScrolling = page.HidesSearchBarWhenScrolling;

		DefinesPresentationContext = true;
	}

	internal void ApplySearchConfiguration(
		ContentView page)
	{
		if (!IsViewLoaded)
			return;

		if (page.SearchPlaceholderValue is not string placeholder)
		{
			NavigationItem.SearchController = null;
			search = null;
			return;
		}

		if (search is null)
		{
			ApplySearch(page);
			return;
		}

		search.SearchBar.Placeholder = placeholder;
		search.SearchBar.ScopeButtonTitles = page.SearchScopeValues.Count > 0
			? [.. page.SearchScopeValues]
			: null;
		search.SearchBar.SelectedScopeButtonIndex = page.SearchScopeIndex.Value;
		search.SearchBar.ShowsScopeBar = page.SearchScopeValues.Count > 0
			&& (!page.HidesSearchScopesWhenEmpty || !string.IsNullOrEmpty(page.SearchText.Value));
	}

	internal void ApplySearchText(
		string value)
	{
		if (search is null)
			return;

		if (search.SearchBar.Text != value)
			search.SearchBar.Text = value;

		if (Page?.HidesSearchScopesWhenEmpty is true)
			search.SearchBar.SetShowsScopeBar(!string.IsNullOrEmpty(value), true);
	}

	internal void ApplySearchScope(
		int value)
	{
		if (search is not null && search.SearchBar.SelectedScopeButtonIndex != value)
			search.SearchBar.SelectedScopeButtonIndex = value;
	}

	void ApplyBackGuard()
	{
		// iOS 15 has no back action to reroute; the toolbar renders a guarded back item instead
		if (!OperatingSystem.IsIOSVersionAtLeast(16))
			return;

		if (Page?.ConfirmLeave is null)
		{
			// the guard is gone: restore the back button's default pop
			ClearBackGuard();
			return;
		}

		// only a page that isn't the stack root has a back button to reroute; setting BackAction
		// on a stack root makes UIKit synthesize a visible back button where none existed
		if (NavigationController is not UINavigationController leavable
			|| leavable.ViewControllers is not { Length: > 0 } controllers
			|| Array.IndexOf(controllers, this) <= 0)
		{
			ClearBackGuard();
			return;
		}

		if (backAction is not null)
			return;

		backAction = UIAction.Create("", null, null, _ => ConfirmBack());
		NavigationItem.BackAction = backAction;
	}

	[SupportedOSPlatform("ios16.0")]
	void ClearBackGuard()
	{
		if (backAction is null)
			return;

		backAction = null;
		NavigationItem.BackAction = null;
	}

	void ApplySheetGuard()
	{
		if (NavigationController is not { PresentingViewController: not null } sheet)
			return;

		bool popover = sheet.PresentationController is UIPopoverPresentationController;

		// a dismissal takes the whole presented stack down, so any guarded page in it vetoes,
		// not just the page that happens to be on top
		bool guarded = sheet.ViewControllers?.Any(
			controller => controller is PageHost page && page.Page?.ConfirmLeave is not null) is true;

		sheet.ModalInPresentation = guarded && !popover;

		if (guarded
			&& sheet.PresentationController is UIPresentationController presentation
			&& presentation.Delegate is not SheetGuard)
		{
			dismissGuard ??= new(this);
			presentation.Delegate = dismissGuard;
		}
	}

	void ApplyPopGestures()
	{
		if (NavigationController is not UINavigationController stack)
			return;

		// a page without a back button has nothing to pop by swipe
		bool free = Page?.ConfirmLeave is null && !HidesBackButton();

		if (stack.InteractivePopGestureRecognizer is UIGestureRecognizer swipe)
			swipe.Enabled = free;

		// iOS 26 pops from anywhere in the content, not just the edge
		if (OperatingSystem.IsIOSVersionAtLeast(26) && stack.InteractiveContentPopGestureRecognizer is UIGestureRecognizer contentSwipe)
			contentSwipe.Enabled = free;
	}

	void ApplyBackButtonVisibility() =>
		NavigationItem.HidesBackButton = HidesBackButton() || ReplacesBackButton();

	bool ReplacesBackButton() =>
		!OperatingSystem.IsIOSVersionAtLeast(16)
		&& Page?.ConfirmLeave is not null
		&& NavigationController?.ViewControllers is { } controllers
		&& Array.IndexOf(controllers, this) > 0
		&& !HidesBackButton();

	UIBarButtonItem GuardedBackItem()
	{
		UIViewController[] controllers = NavigationController!.ViewControllers!;
		UINavigationItem previous = controllers[Array.IndexOf(controllers, this) - 1].NavigationItem;

		UIButtonConfiguration configuration = UIButtonConfiguration.PlainButtonConfiguration;
		configuration.Image = UIImage.GetSystemImage(
			"chevron.backward",
			UIImageSymbolConfiguration.Create(17, UIImageSymbolWeight.Semibold, UIImageSymbolScale.Large));
		configuration.Title = previous.BackButtonDisplayMode switch
		{
			UINavigationItemBackButtonDisplayMode.Minimal => null,
			UINavigationItemBackButtonDisplayMode.Generic => NSBundle.FromClass(new Class(typeof(UIView))).GetLocalizedString("Back", "Back", null),
			_ => previous.BackButtonTitle ?? previous.Title
		};
		configuration.ImagePadding = 6;
		configuration.ContentInsets = new(0, -8, 0, 0);

		UIButton button = UIButton.GetButton(configuration, UIAction.Create(_ => ConfirmBack()));
		button.AccessibilityLabel = configuration.Title ?? "Back";

		return new(button);
	}

	bool HidesBackButton()
	{
		if (NavigationController is not UINavigationController stack
			|| stack.ViewControllers is not UIViewController[] controllers)
			return false;

		// HidesBackButton belongs to the top item, so the page below decides whether this page
		// shows a back button at all
		int index = Array.IndexOf(controllers, this);

		return index > 0
			&& controllers[index - 1] is PageHost previous
			&& previous.Page?.BackButtonStyle is BackButtonStyle.None;
	}

	void PreserveNavigationBarAppearance()
	{
		if (SkeleApplication.Current?.IsSwitchingTabs is not true
			|| Page is not ContentView page
			|| FindScrolling(page)?.Native is not UIScrollView scroll
			|| scroll.ContentOffset.Y + scroll.AdjustedContentInset.Top <= 0.5
			|| NavigationController?.NavigationBar is not UINavigationBar bar)
			return;

		savedScrollEdgeAppearance = NavigationItem.ScrollEdgeAppearance;
		savedCompactScrollEdgeAppearance = NavigationItem.CompactScrollEdgeAppearance;
		preservesNavigationBarAppearance = true;

		NavigationItem.ScrollEdgeAppearance = bar.StandardAppearance;
		NavigationItem.CompactScrollEdgeAppearance = bar.CompactAppearance ?? bar.StandardAppearance;
	}

	void RestoreNavigationBarAppearance()
	{
		if (!preservesNavigationBarAppearance)
			return;

		NavigationItem.ScrollEdgeAppearance = savedScrollEdgeAppearance;
		NavigationItem.CompactScrollEdgeAppearance = savedCompactScrollEdgeAppearance;
		savedScrollEdgeAppearance = null;
		savedCompactScrollEdgeAppearance = null;
		preservesNavigationBarAppearance = false;
	}

	// ReSharper disable once AsyncVoidMethod
	async void ConfirmBack()
	{
		if (Page?.ConfirmLeave is Func<Task<bool>> confirm && !await confirm())
			return;

		if (NavigationController is { ViewControllers.Length: > 1 } stack)
			stack.PopViewController(true);
		else
			NavigationController?.DismissViewController(true, null);
	}

	// ReSharper disable once AsyncVoidMethod
	async void ConfirmDismiss()
	{
		if (NavigationController is UINavigationController stack)
		{
			// every guarded page in the stack gets a veto, top down; the first no keeps the modal open
			foreach (UIViewController controller in (stack.ViewControllers ?? []).Reverse())
			{
				if (controller is PageHost page
					&& page.Page?.ConfirmLeave is Func<Task<bool>> confirm
					&& !await confirm())
					return;
			}
		}
		else if (Page?.ConfirmLeave is Func<Task<bool>> confirm && !await confirm())
			return;

		NavigationController?.DismissViewController(true, null);
	}


	protected override void Dispose(
		bool disposing)
	{
		if (disposing)
		{
			RemoveNavigationAccessory();
			RestoreTopScrollEdgeStyle();
			RemoveLive(this);
			menuActions.Clear();
			themeChange?.Dispose();
			themeChange = null;
			NSNotificationCenter.DefaultCenter.RemoveObserver(this);
		}

		base.Dispose(disposing);
	}


	internal void ApplyLeaveGuard()
	{
		if (Page is null || !IsViewLoaded)
			return;

		if (!OperatingSystem.IsIOSVersionAtLeast(16))
		{
			ApplyToolbar(Page);
			ApplyBackButtonVisibility();
		}

		ApplyBackGuard();
		ApplySheetGuard();
		ApplyPopGestures();
	}


	public override UIStatusBarStyle PreferredStatusBarStyle() =>
		Page?.StatusBarValue switch
		{
			StatusBarStyle.Light => UIStatusBarStyle.LightContent,
			StatusBarStyle.Dark => UIStatusBarStyle.DarkContent,
			_ => UIStatusBarStyle.Default
		};

	public override void ViewDidLoad()
	{
		base.ViewDidLoad();

		if (Page is null)
			return;

		UpdateSystemInsets();
		InstallPage();

		// numeric keyboards have no return key, so tapping outside is the only way out
		dismissKeyboard = new(() => View!.EndEditing(true))
		{
			CancelsTouchesInView = false
		};
		dismissKeyboard.ShouldReceiveTouch = (_, touch) =>
			FirstResponder(View!) is not UIView focused || !IsWithin(focused, touch.View);
		View!.AddGestureRecognizer(dismissKeyboard);

		if (OperatingSystem.IsIOSVersionAtLeast(17))
			themeChange = RegisterForTraitChanges([typeof(UITraitUserInterfaceStyle)], (_, _) => ApplyThemeChange());
	}

	[ObsoletedOSPlatform("ios17.0")]
	public override void TraitCollectionDidChange(
		UITraitCollection? previousTraitCollection)
	{
		base.TraitCollectionDidChange(previousTraitCollection);

		// trait registration only exists from iOS 17; earlier versions report appearance changes here
		if (!OperatingSystem.IsIOSVersionAtLeast(17)
			&& previousTraitCollection?.UserInterfaceStyle != TraitCollection.UserInterfaceStyle)
			ApplyThemeChange();
	}

	public override void ViewWillAppear(
		bool animated)
	{
		base.ViewWillAppear(animated);
		RestoreNavigationBarAppearance();

		if (Page is null)
			return;

		// before the transition: a lit row fades out with the pop, not after it
		IUIViewControllerTransitionCoordinator? previous = appearingTransition;
		IUIViewControllerTransitionCoordinator? transition = animated ? this.GetTransitionCoordinator() : null;
		appearingTransition = transition;

		try
		{
			Page.NotifyAppearing();
		}
		finally
		{
			appearingTransition = previous;
		}

		// before the glass sheets of iOS 26 a sheet is see-through wherever its page doesn't reach while the height
		// animates
		if (hasContentDetent
			&& !OperatingSystem.IsIOSVersionAtLeast(26)
			&& NavigationController?.View is UIView wrapper)
			wrapper.BackgroundColor = Page.Native.BackgroundColor;

		ApplyPopDetent(transition);

		NavigationController?.SetNavigationBarHidden(Page.HidesNavigationBar, animated);
		TransitionNavigationAccessory(!Page.HidesNavigationBar, animated);
		ApplyTitleStyle(Page);
		ApplyBarAppearance(Page);

		// a bottom toolbar and the floating tab bar share the same edge: the toolbar only shows when
		// the tab bar is gone — a page that wants one sets HidesTabBar
		bool hasToolbar = Page.BottomToolbarItems.Count > 0
			&& (HidesBottomBarWhenPushed || TabBarController is null);

		NavigationController?.SetToolbarHidden(!hasToolbar, animated);

		if (TabBarController is UITabBarController tabs
			&& OperatingSystem.IsIOSVersionAtLeast(26)
			&& SkeleApplication.Current is { Accessory: { } accessory } app)
			tabs.SetBottomAccessory(app.AccessoryWanted && !HidesBottomBarWhenPushed ? accessory : null, animated);

		ApplyNavigationTint(Page);
		ApplyToolbar(Page);

		ApplyBackGuard();
		ApplySheetGuard();
		ApplyBackButtonVisibility();
	}

	public override void ViewDidAppear(
		bool animated)
	{
		base.ViewDidAppear(animated);

		hasAppeared = true;

		if (NavigationController is UINavigationController stack)
			PendingDetentPages.Remove(stack);

		ApplyPopGestures();

		SkeleApplication.Current?.CompleteTabSelection(this);
		Page?.NotifyAppeared();

		if (Page is ContentView page)
		{
			SetNavigationAccessoryActive(!page.HidesNavigationBar);
			ApplyBarAppearance(page);
			ApplyToolbar(page);
			NavigationController?.NavigationBar.SetNeedsLayout();
			NavigationController?.NavigationBar.LayoutIfNeeded();
		}

		// the sheet's content detent follows the page that just appeared
		ContentMeasureInvalidated();
	}

	public override void ViewWillDisappear(
		bool animated)
	{
		base.ViewWillDisappear(animated);

		TransitionNavigationAccessory(false, animated);
		PreserveNavigationBarAppearance();
		Page?.NotifyDisappearing();
	}

	public override void ViewSafeAreaInsetsDidChange()
	{
		base.ViewSafeAreaInsetsDidChange();

		View?.SetNeedsLayout();
	}

	internal void AnimateAlongsideSidebar()
	{
		if (!IsViewLoaded
			|| View is not UIView view
			|| Page is not { IsRealized: true } page)
			return;

		void Layout()
		{
			view.SetNeedsLayout();
			view.LayoutIfNeeded();
			page.Native.LayoutIfNeeded();
		}

		double duration = UIView.InheritedAnimationDuration;
		if (duration <= 0)
		{
			Layout();
			return;
		}

		UIView.AnimateNotify(
			duration,
			0,
			UIViewAnimationOptions.AllowUserInteraction
				| UIViewAnimationOptions.BeginFromCurrentState,
			Layout,
			static _ => { });
	}

	public override void ViewLayoutMarginsDidChange()
	{
		base.ViewLayoutMarginsDidChange();

		UpdateSystemInsets();
	}

	void UpdateSystemInsets()
	{
		// a page measured before it is shown has no window and no margins yet; it keeps the ones
		// it was given until it has real ones
		if (Page is not ContentView page || View?.Window is null)
			return;

		NSDirectionalEdgeInsets insets = SystemMinimumLayoutMargins;
		page.UpdatePageSystemInsets(new(
			insets.Leading,
			insets.Top,
			insets.Trailing,
			insets.Bottom),
			View?.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft);
	}

	UIVerticalBarEdge CurrentVerticalBarEdge()
	{
#pragma warning disable CA1416 // UIVerticalBarEdge only exists in the iOS 27.1 SDK
		if (!OperatingSystem.IsIOSVersionAtLeast(27, 1) || View is not UIView view)
			return UIVerticalBarEdge.Unspecified;

		// the vertical-bar inset lives on the window for a trailing bar, so prefer the
		// window's traits over the controller's.
		UITraitCollection traits = view.Window?.TraitCollection ?? view.TraitCollection;
		UIVerticalBarEdge preferred = traits.VerticalBarEdge;
		if (preferred is UIVerticalBarEdge.Unspecified)
			preferred = VerticalBarEdgeFromFrames(view);

		// the trait reports the system's preferred edge even when no vertical bar is visible.
		// a visible bar always contributes a horizontal safe-area inset; without one the page
		// is still using its horizontal bar chrome.
		UIEdgeInsets safe = view.SafeAreaInsets;
		return preferred is not UIVerticalBarEdge.Unspecified
			&& (safe.Left > 0.5 || safe.Right > 0.5)
				? preferred
				: UIVerticalBarEdge.Unspecified;
#pragma warning restore CA1416
	}

	UIVerticalBarEdge VerticalBarEdgeFromFrames(
		UIView view)
	{
#pragma warning disable CA1416 // UIVerticalBarEdge only exists in the iOS 27.1 SDK
		if (TabBarController?.TabBar is UITabBar tab
			&& !tab.Hidden
			&& tab.Bounds.Height > tab.Bounds.Width + 0.5)
		{
			CGRect frame = tab.ConvertRectToView(tab.Bounds, view);
			return frame.GetMidX() > view.Bounds.Width / 2
				? UIVerticalBarEdge.Trailing
				: UIVerticalBarEdge.Leading;
		}

		if (NavigationController?.NavigationBar is UINavigationBar bar
			&& !bar.Hidden
			&& bar.Bounds.Height > bar.Bounds.Width + 0.5)
		{
			CGRect frame = bar.ConvertRectToView(bar.Bounds, view);
			return frame.GetMidX() > view.Bounds.Width / 2
				? UIVerticalBarEdge.Trailing
				: UIVerticalBarEdge.Leading;
		}

		return UIVerticalBarEdge.Unspecified;
#pragma warning restore CA1416
	}

	[SupportedOSPlatform("ios27.1")]
	static SafeAreaEdges VerticalBarSafeAreaEdge(
		UIVerticalBarEdge edge,
		bool rightToLeft)
	{
#pragma warning disable CA1416 // UIVerticalBarEdge only exists in the iOS 27.1 SDK
		return edge switch
		{
			UIVerticalBarEdge.Leading => rightToLeft ? SafeAreaEdges.Trailing : SafeAreaEdges.Leading,
			UIVerticalBarEdge.Trailing => rightToLeft ? SafeAreaEdges.Leading : SafeAreaEdges.Trailing,
			_ => SafeAreaEdges.None
		};
#pragma warning restore CA1416
	}

	void UpdateVerticalBarBleed(
		UIVerticalBarEdge edge)
	{
		View? scrolling = Page is ContentView page ? FindScrolling(page) : null;
		SafeAreaEdges edges = SafeAreaEdges.None;

		if (scrolling is not null
			&& Page is ContentView scrollPage
			&& scrollPage.ScrollsUnderBars)
		{
			bool rightToLeft = View?.EffectiveUserInterfaceLayoutDirection
				is UIUserInterfaceLayoutDirection.RightToLeft;
			SafeAreaEdges barEdge = OperatingSystem.IsIOSVersionAtLeast(27, 1)
				? VerticalBarSafeAreaEdge(edge, rightToLeft)
				: SafeAreaEdges.None;

			if (barEdge is not SafeAreaEdges.None
				&& scrollPage.SafeAreaEdges.HasFlag(barEdge))
				edges = barEdge;
		}

		if (!ReferenceEquals(barBleedView, scrolling))
		{
			barBleedView?.SetBarBleedEdges(SafeAreaEdges.None);
			barBleedView = scrolling;
		}

		if (scrolling is not null)
			scrolling.SetBarBleedEdges(edges);
	}

	bool IsVerticalNavigationBar()
	{
		if (NavigationController?.NavigationBar is not UINavigationBar bar || bar.Hidden)
			return false;

		return bar.Bounds.Height > bar.Bounds.Width;
	}

	void UpdateTopScrollEdgeForVerticalBar(
		UIVerticalBarEdge edge)
	{
		bool vertical = IsVerticalNavigationBar();

		if (verticalBarEdgeKnown
			&& verticalBarEdge == edge
			&& verticalNavigationBarKnown
			&& verticalNavigationBar == vertical)
			return;

		verticalBarEdgeKnown = true;
		verticalBarEdge = edge;
		verticalNavigationBarKnown = true;
		verticalNavigationBar = vertical;

		if (Page is ContentView page)
		{
			ApplyNavigationBarMinimization(page);
			ApplyTopScrollEdgeStyle(page);
		}
	}

	public override void ViewDidLayoutSubviews()
	{
		base.ViewDidLayoutSubviews();

		if (Page is null)
			return;

		if (textSizeOutdated && View?.Window is not null)
		{
			textSizeOutdated = false;
			Page.InvalidateSubtree();
		}

		LayoutNavigationAccessory();
		UpdateSystemInsets();

		// a push or pop keeps this view at its pre-transition size until it commits; matching the
		// wrapper first lets the page lay out at the sheet's final size in a single pass
		SyncHostToSheet();

		UIEdgeInsets safe = View!.SafeAreaInsets;
		UpdatePopoverInsets(safe);

		Thickness extra = Page.PageExtraInsets;
		Thickness pageSafeArea = usesSystemScrollInsets
			? new(safe.Left, 0, safe.Right, 0)
			: new(safe.Left, safe.Top, safe.Right, safe.Bottom);
		CGRect frame = View.Bounds;

		nfloat availableWidth = frame.Width - (nfloat)extra.Horizontal;
		nfloat chrome = (nfloat)SheetChromeHeight(Page);

		if (contentWidth != availableWidth || contentChrome != chrome)
		{
			contentWidth = availableWidth;
			contentChrome = chrome;
			ContentMeasureInvalidated();
		}

		Page.UpdatePageLayout(pageSafeArea, keyboardCover);

		Page.ApplyHostFrame(new(frame.X, frame.Y, frame.Width, frame.Height));

		UpdatePopoverSize();

		UIVerticalBarEdge currentVerticalBarEdge = CurrentVerticalBarEdge();
		UpdateVerticalBarBleed(currentVerticalBarEdge);
		UpdateTopScrollEdgeForVerticalBar(currentVerticalBarEdge);

		if (keyboardCover <= 0 || keyboardFocus is not UIView focused)
			return;

		Page.Native.LayoutIfNeeded();

		CGRect target = focused.ConvertRectToView(focused.Bounds, View);
		nfloat bottomInset = Page.SafeAreaEdges.HasFlag(SafeAreaEdges.Bottom)
			? (nfloat)Math.Max(safe.Bottom, extra.Bottom)
			: 0;
		nfloat visibleBottom = frame.GetMaxY() - bottomInset - keyboardCover;
		nfloat hidden = target.GetMaxY() + 8 - visibleBottom;

		if (hidden > 0)
		{
			Page.UpdatePageLayout(pageSafeArea, keyboardCover, Math.Min(hidden, keyboardCover));
			Page.Native.LayoutIfNeeded();
		}
	}

	public override void ViewDidDisappear(
		bool animated)
	{
		base.ViewDidDisappear(animated);

		RestoreNavigationBarAppearance();
		Page?.NotifyDisappeared();
		if (!ReferenceEquals(NavigationController?.TopViewController, this))
			SetNavigationAccessoryActive(false);

		if (Page is ContentView page)
			DetachToolbarBindings(page);

		if (IsMovingFromParentViewController)
			Page?.Unrealize();
	}
}
