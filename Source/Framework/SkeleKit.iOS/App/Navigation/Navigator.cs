using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ObjCRuntime;
using SafariServices;

namespace SkeleKit;

internal sealed class Navigator(
	ViewRegistry registry,
	IServiceProvider services,
	Func<UINavigationController?> activeStack,
	Func<SplitViewColumn, UINavigationController?> columnStack,
	Action<string> selectTab) : INavigator
{
	readonly ILogger<Navigator> logger = services.GetRequiredService<ILogger<Navigator>>();


	sealed class PopoverStay : UIPopoverPresentationControllerDelegate
	{
		public PopoverStay()
		{ }

		// ReSharper disable once UnusedMember.Local
		public PopoverStay(
			NativeHandle handle) : base(handle)
		{ }


		public override UIModalPresentationStyle GetAdaptivePresentationStyle(
			UIPresentationController forPresentationController) =>
			UIModalPresentationStyle.None;
	}


	static readonly PopoverStay Stay = new();


	static UIViewController? Root() =>
		KeyWindow.Current?.RootViewController;

	static UIViewController? Top()
	{
		UIViewController? controller = Root();

		while (controller?.PresentedViewController is UIViewController presented)
			controller = presented;

		return controller;
	}

	static PageHost? TopPresentedHost()
	{
		if (Root()?.PresentedViewController is null)
			return null;

		return Top() switch
		{
			UINavigationController { TopViewController: PageHost host } => host,
			PageHost host => host,
			_ => null
		};
	}

	void Present<T>(
		UIAlertController alert,
		TaskCompletionSource<T> completion)
	{
		if (Top() is UIViewController top)
			top.PresentViewController(alert, true, null);
		else
		{
			logger.LogWarning("Failed to present alert because no active view controller is available.");
			completion.SetResult(default!);
		}
	}

	void Present(
		UIAlertController alert,
		TaskCompletionSource completion)
	{
		if (Top() is UIViewController top)
			top.PresentViewController(alert, true, null);
		else
		{
			logger.LogWarning("Failed to present alert because no active view controller is available.");
			completion.SetResult();
		}
	}

	Task PresentCore(
		PageHost host,
		ModalStyle style)
	{
		UINavigationController wrapper = new(host);
		IReadOnlyList<Detent> detents = style.Detents ?? [Detent.Large];
		ConfigurePresentation(wrapper, style, detents, host);

		return PresentOnTop(wrapper);
	}

	Task PresentSafari(
		SFSafariViewController browser,
		ModalStyle style)
	{
		ModalStyle safariStyle = SafariStyle(style);
		IReadOnlyList<Detent> detents = safariStyle.Detents ?? [Detent.Large];
		ConfigurePresentation(browser, safariStyle, detents, null);

		return PresentOnTop(browser);
	}

	Task PresentOnTop(
		UIViewController controller)
	{
		TaskCompletionSource completion = new();
		bool started = false;

		void Attempt()
		{
			if (started || completion.Task.IsCompleted)
				return;

			UIViewController? presenter = Root();

			while (presenter?.PresentedViewController is UIViewController presented)
			{
				if (ReferenceEquals(presented, controller))
				{
					// the controller is already up: an earlier attempt presented it
					completion.TrySetResult();
					return;
				}

				if (presented.IsBeingPresented
					|| presented.IsBeingDismissed
					|| presented.View?.Window is null)
				{
					// the state update lands within the current run loop
					CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(Attempt);
					return;
				}

				presenter = presented;
			}

			if (presenter is null)
			{
				logger.LogWarning("Failed to present modal because no active view controller is available.");
				completion.TrySetResult();
				return;
			}

			if (ReferenceEquals(presenter, controller))
			{
				// a hosted sheet window makes the controller its own window's root: it is up already
				completion.TrySetResult();
				return;
			}

			started = true;
			presenter.PresentViewController(controller, true, completion.SetResult);
		}

		Attempt();

		return completion.Task;
	}

	static void ConfigurePresentation(
		UIViewController controller,
		ModalStyle style,
		IReadOnlyList<Detent> detents,
		PageHost? host)
	{
		controller.ModalPresentationStyle = NativePresentation(style);

		if (style.Presentation is ModalPresentation.PageSheet
			&& controller.SheetPresentationController is UISheetPresentationController sheet)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(16))
				ApplyDetents(sheet, detents, host);
			else
				ApplySystemDetents(sheet, detents, host);

			if (style.Grabber is not SheetGrabber.Automatic)
				sheet.PrefersGrabberVisible = style.Grabber is SheetGrabber.Visible;

			if (OperatingSystem.IsIOSVersionAtLeast(27))
			{
				sheet.PreferredPlacement = style.SheetPlacement switch
				{
					SheetPlacement.Leading => UISheetPresentationControllerPlacement.Leading,
					SheetPlacement.Center => UISheetPresentationControllerPlacement.Center,
					SheetPlacement.Trailing => UISheetPresentationControllerPlacement.Trailing,
					_ => UISheetPresentationControllerPlacement.Automatic
				};
			}
		}

		if (style.Presentation is ModalPresentation.Popover
			&& style.Anchor is { IsRealized: true } anchor
			&& controller.PopoverPresentationController is UIPopoverPresentationController popover)
		{
			popover.SourceView = anchor.Native;
			popover.SourceRect = anchor.Native.Bounds;
			popover.PermittedArrowDirections = Directions(style.Arrows);

			popover.Delegate = Stay;

			if (host is not null)
			{
				host.LoadViewIfNeeded();

				Size maximum = DefaultPopoverMaximum(anchor);
				Size content = host.MeasurePopover(maximum);

				// UINavigationController adds its bar heights to the preferred content size
				// even while hidden, so remove the chrome already included in the measurement.
				double chrome = NavigationChrome(controller);
				host.ConfigurePopover(maximum);
				controller.PreferredContentSize = new CGSize(content.Width, Math.Max(1, content.Height - chrome));
			}
		}
	}

	static Size DefaultPopoverMaximum(
		View anchor)
	{
		CGRect bounds = anchor.Native.Window?.Bounds ?? new CGRect(0, 0, 320, 640);
		double width = Math.Min(320, Math.Max(1, bounds.Width - 40));
		double height = Math.Min(bounds.Height * 0.8, Math.Max(1, bounds.Height - 80));

		return new(width, Math.Max(1, height));
	}

	static double NavigationChrome(
		UIViewController controller)
	{
		if (controller is not UINavigationController navigation)
			return 0;

		double height = navigation.NavigationBar.Bounds.Height;
		if (height <= 0)
			height = Math.Max(0, navigation.NavigationBar.IntrinsicContentSize.Height);

		if (!navigation.ToolbarHidden)
		{
			double toolbar = navigation.Toolbar.Bounds.Height;
			if (toolbar <= 0)
				toolbar = Math.Max(0, navigation.Toolbar.IntrinsicContentSize.Height);

			height += toolbar;
		}

		return height;
	}

	static UIModalPresentationStyle NativePresentation(
		ModalStyle style) =>
		style.Presentation switch
		{
			ModalPresentation.FullScreen => UIModalPresentationStyle.FullScreen,
			ModalPresentation.FormSheet => UIModalPresentationStyle.FormSheet,
			ModalPresentation.CurrentContext => UIModalPresentationStyle.CurrentContext,
			ModalPresentation.OverFullScreen => UIModalPresentationStyle.OverFullScreen,
			ModalPresentation.OverCurrentContext => UIModalPresentationStyle.OverCurrentContext,
			ModalPresentation.Popover => UIModalPresentationStyle.Popover,
			ModalPresentation.PageSheet => UIModalPresentationStyle.PageSheet,
			_ => UIModalPresentationStyle.Automatic
		};

	static ModalStyle SafariStyle(
		ModalStyle style) =>
		style.Presentation is ModalPresentation.PageSheet
			&& style.Detents is { } detents
			&& detents.Any(detent => detent.Kind is DetentKind.Content)
			? ModalStyle.FullScreen
			: style;

	[SupportedOSPlatform("ios16.0")]
	static void ApplyDetents(
		UISheetPresentationController sheet,
		IReadOnlyList<Detent> detents,
		PageHost? host)
	{
		if (host is not null && detents.Any(detent => detent.Kind == DetentKind.Content))
			host.AttachContentDetent();

		sheet.Detents = [.. detents.Select(detent => NativeDetent(detent, host))];

		if (Identifier(detents[0]) is UISheetPresentationControllerDetentIdentifier identifier)
			sheet.SelectedDetentIdentifier = identifier;

		sheet.PrefersGrabberVisible = detents.Count > 1;
	}

	// custom detents arrived in iOS 16. Earlier versions build fixed-height detents through UIKit's private
	// factory and rebuild them whenever the content changes, or round to the closer system detent without it.
	static void ApplySystemDetents(
		UISheetPresentationController sheet,
		IReadOnlyList<Detent> detents,
		PageHost? host)
	{
		if (!LegacyDetents.SupportsHeights)
		{
			RoundToSystemDetents(sheet, detents, host);
			return;
		}

		if (host is not null && detents.Any(detent => detent.Kind == DetentKind.Content))
		{
			host.AttachContentDetent();
			host.SheetDetents = detents;
		}

		sheet.Detents = SystemHeightDetents(detents, host);

		if (Identifier(detents[0]) is UISheetPresentationControllerDetentIdentifier identifier)
			sheet.SelectedDetentIdentifier = identifier;

		sheet.PrefersGrabberVisible = detents.Count > 1;
	}

	internal static void RefreshSystemDetents(
		UINavigationController stack,
		UISheetPresentationController sheet,
		bool layoutNow = false,
		bool animated = true)
	{
		if (stack.ViewControllers is not [PageHost anchor, ..] || anchor.SheetDetents is not IReadOnlyList<Detent> detents)
			return;

		UISheetPresentationControllerDetent[] updated = SystemHeightDetents(detents, anchor);

		void Apply()
		{
			sheet.Detents = updated;

			// new detents only move the sheet on the next layout pass; a push sizes its incoming
			// page from the sheet right away, so it has to see the new height already
			if (layoutNow && sheet.ContainerView is UIView container)
			{
				container.SetNeedsLayout();
				container.LayoutIfNeeded();
			}
		}

		if (!animated || UIAccessibility.IsReduceMotionEnabled)
			Apply();
		else
			sheet.AnimateChanges(Apply);
	}

	static UISheetPresentationControllerDetent[] SystemHeightDetents(
		IReadOnlyList<Detent> detents,
		PageHost? anchor)
	{
		double maximum = SheetMaximum();

		return
		[
			.. detents.Select(detent => detent.Kind switch
			{
				DetentKind.Medium => UISheetPresentationControllerDetent.CreateMediumDetent(),
				DetentKind.Large => UISheetPresentationControllerDetent.CreateLargeDetent(),
				DetentKind.Content when anchor is null => UISheetPresentationControllerDetent.CreateLargeDetent(),
				DetentKind.Content => LegacyDetents.Height(
					CustomIdentifier(detent),
					detent.Resolve(maximum, MeasureSheetContent(anchor, maximum))),
				_ => LegacyDetents.Height(CustomIdentifier(detent), detent.Resolve(maximum))
			})
		];
	}

	static void RoundToSystemDetents(
		UISheetPresentationController sheet,
		IReadOnlyList<Detent> detents,
		PageHost? host)
	{
		double maximum = SheetMaximum();

		// the medium detent rests at about half the available height
		UISheetPresentationControllerDetentIdentifier[] identifiers =
		[
			.. detents.Select(detent => detent.Kind switch
			{
				DetentKind.Medium => 0,
				DetentKind.Large => maximum,
				DetentKind.Content when host is not null => MeasureSheetContent(host, maximum),
				DetentKind.Content => maximum,
				_ => detent.Resolve(maximum)
			} <= maximum / 2
				? UISheetPresentationControllerDetentIdentifier.Medium
				: UISheetPresentationControllerDetentIdentifier.Large)
		];
		UISheetPresentationControllerDetentIdentifier[] distinct = [.. identifiers.Distinct().OrderBy(identifier => identifier is UISheetPresentationControllerDetentIdentifier.Large)];

		sheet.Detents =
		[
			.. distinct.Select(identifier => identifier is UISheetPresentationControllerDetentIdentifier.Medium
				? UISheetPresentationControllerDetent.CreateMediumDetent()
				: UISheetPresentationControllerDetent.CreateLargeDetent())
		];
		sheet.SelectedDetentIdentifier = identifiers[0];
		sheet.PrefersGrabberVisible = distinct.Length > 1;
	}

	// the large detent leaves the top safe area and a small gap above the sheet
	internal static double SheetMaximum()
	{
		UIWindow? window = KeyWindow.Current;

		return window is null
			? UIScreen.MainScreen.Bounds.Height
			: window.Bounds.Height - window.SafeAreaInsets.Top - window.SafeAreaInsets.Bottom - 10;
	}

	static double MeasureSheetContent(
		PageHost anchor,
		double maximum)
	{
		if (anchor.HeldContentHeight is double held)
			return held;

		PageHost page = anchor.ContentPage();

		// a sheet that isn't presented yet hasn't laid out its page
		if (page.View is UIView view && view.Bounds.Width <= 0)
		{
			view.Frame = UIScreen.MainScreen.Bounds;
			view.LayoutIfNeeded();
		}

		return page.MeasureContent(maximum, anchor);
	}

	[SupportedOSPlatform("ios16.0")]
	static UISheetPresentationControllerDetent NativeDetent(
		Detent detent,
		PageHost? host) =>
		detent.Kind switch
		{
			DetentKind.Medium => UISheetPresentationControllerDetent.CreateMediumDetent(),
			DetentKind.Large => UISheetPresentationControllerDetent.CreateLargeDetent(),
			DetentKind.Content when host is PageHost page => ContentDetent(detent, page),
			DetentKind.Content => UISheetPresentationControllerDetent.CreateLargeDetent(),
			DetentKind.Height => UISheetPresentationControllerDetent.Create(
				CustomIdentifier(detent),
				context => (nfloat)detent.Resolve(context.MaximumDetentValue)),
			_ => UISheetPresentationControllerDetent.Create(
				CustomIdentifier(detent),
				context => (nfloat)detent.Resolve(context.MaximumDetentValue))
		};

	[SupportedOSPlatform("ios16.0")]
	static UISheetPresentationControllerDetent ContentDetent(
		Detent detent,
		PageHost host)
	{
		WeakReference<PageHost> weakHost = new(host);

		return UISheetPresentationControllerDetent.Create(
			CustomIdentifier(detent),
			context =>
			{
				double maximum = context.MaximumDetentValue;
				double content = maximum;

				if (weakHost.TryGetTarget(out PageHost? anchor))
				{
					anchor.MaximumDetentValue = maximum;

					PageHost page = anchor.ContentPage();
					content = anchor.HeldContentHeight ?? page.MeasureContent(maximum, anchor);
				}

				return (nfloat)detent.Resolve(maximum, content);
			});
	}

	static string CustomIdentifier(
		Detent detent) =>
		$"SkeleKit.{detent.Kind}.{detent.Value.ToString("R", CultureInfo.InvariantCulture)}";

	static UISheetPresentationControllerDetentIdentifier? Identifier(
		Detent detent) =>
		detent.Kind switch
		{
			DetentKind.Medium => UISheetPresentationControllerDetentIdentifier.Medium,
			DetentKind.Large => UISheetPresentationControllerDetentIdentifier.Large,
			_ => null
		};

	static UIPopoverArrowDirection Directions(
		PopoverArrow arrows)
	{
		UIPopoverArrowDirection native = 0;

		if (arrows.HasFlag(PopoverArrow.Up))
			native |= UIPopoverArrowDirection.Up;
		if (arrows.HasFlag(PopoverArrow.Down))
			native |= UIPopoverArrowDirection.Down;
		if (arrows.HasFlag(PopoverArrow.Left))
			native |= UIPopoverArrowDirection.Left;
		if (arrows.HasFlag(PopoverArrow.Right))
			native |= UIPopoverArrowDirection.Right;

		return native == 0 ? UIPopoverArrowDirection.Any : native;
	}

	static SFSafariViewControllerDismissButtonStyle NativeDismissButtonStyle(
		SafariDismissButtonStyle style) =>
		style switch
		{
			SafariDismissButtonStyle.Done => SFSafariViewControllerDismissButtonStyle.Done,
			SafariDismissButtonStyle.Cancel => SFSafariViewControllerDismissButtonStyle.Cancel,
			_ => SFSafariViewControllerDismissButtonStyle.Close
		};


	readonly List<PageHost> hosts = [];


	PageHost Host(
		ContentView page)
	{
		if (page is { Host: not null, IsRealized: true })
			throw new InvalidOperationException($"This {page.GetType().Name} is already presented. Create a new instance per navigation.");

		return Track(page);
	}

	PageHost Track(
		ContentView page)
	{
		PageHost host = new(page);
		hosts.Add(host);

		return host;
	}

	void Prune()
	{
		// a split view keeps several column stacks alive at once, so a host is only stale
		// when neither the active stack nor its own column still contains it
		UIViewController?[]? active = activeStack()?.ViewControllers;

		hosts.RemoveAll(host =>
			active?.Contains(host) != true
			&& host.NavigationController?.ViewControllers?.Contains(host) != true
			&& host.PresentingViewController is null);
	}


	public Task SelectTabAsync(
		string title)
	{
		selectTab(title);

		return Task.CompletedTask;
	}


	// a content sheet is as tall as its visible page, so the flag travels along the stack
	static void Push(
		UINavigationController stack,
		PageHost host)
	{
		if (stack.TopViewController is PageHost previous && previous.HasContentDetent)
		{
			host.AttachContentDetent();
			bool resized = PrepareContentPush(stack, previous, host);
			stack.PushViewController(host, true);
			PageHost.SetPendingDetentPage(stack, null);

			// a sheet that shrinks follows the page once the push is under way
			if (!resized)
				host.ContentMeasureInvalidated();

			return;
		}

		stack.PushViewController(host, true);
	}

	// resizes the sheet for a taller incoming page before the push; returns false when the sheet
	// was left as is, so a shorter page shrinks it once the push has started
	static bool PrepareContentPush(
		UINavigationController stack,
		PageHost previous,
		PageHost host)
	{
		// A navigation push snapshots its pages before the transition starts. If the sheet is
		// still at the old detent at that point, the snapshot is the old height and stays there
		// while the sheet chrome grows around it. Measuring and resizing first makes the
		// snapshots full height; the growing card then reveals them instead of clipping them.
		if (stack.SheetPresentationController is not UISheetPresentationController sheet
			|| stack.View is not UIView wrapper)
			return false;

		PageHost anchor = stack.ViewControllers is { Length: > 0 } controllers
			&& controllers[0] is PageHost first
				? first
				: previous;

		bool modern = OperatingSystem.IsIOSVersionAtLeast(16);
		double maximum = modern ? anchor.MaximumDetentValue : SheetMaximum();

		// before iOS 16 only sheets on the private height detents can follow their content
		if (maximum <= 0 || (!modern && anchor.SheetDetents is null))
			return false;

		PageHost.SetPendingDetentPage(stack, host);

		// Outside a window UIKit reports no layout margins, so content inset by them would measure
		// wider than it shows and wrap onto fewer lines. The incoming page fills the same sheet as
		// the one it replaces, so it shares that page's margins.
		if (previous.Page is ContentView outgoing && host.Page is ContentView incoming)
			incoming.UpdatePageSystemInsets(outgoing.PageSystemInsets, outgoing.PageIsRightToLeft);

		UIView hostView = host.View!;
		hostView.Frame = new(0, 0, wrapper.Bounds.Width, wrapper.Bounds.Height);
		hostView.LayoutIfNeeded();

		double content = host.MeasureContent(maximum, anchor);
		nfloat resolved = (nfloat)content + wrapper.SafeAreaInsets.Bottom;

		// Shrinking first would give the shorter page its final height while the card still
		// animates down from the taller one, leaving the card see-through beneath the page. At the
		// sheet's height it fills the card instead, and shrinks with it once the push is under way.
		if (resolved < wrapper.Bounds.Height)
		{
			PageHost.SetPendingDetentPage(stack, null);
			return false;
		}

		hostView.Frame = new(0, 0, wrapper.Bounds.Width, resolved);
		hostView.LayoutIfNeeded();

		if (modern)
			sheet.AnimateChanges(sheet.InvalidateDetents);
		else
			RefreshSystemDetents(stack, sheet, layoutNow: true);

		return true;
	}


	public Task PushAsync<TViewModel>() where TViewModel : class =>
		PushAsync(registry.CreateViewModel(typeof(TViewModel), services));

	public Task PushAsync(
		Type viewModel) =>
		PushAsync(registry.CreateViewModel(viewModel, services));

	public Task PushAsync(
		object viewModel)
	{
		if (activeStack() is not UINavigationController stack)
			throw new InvalidOperationException("There is no navigation stack to push onto.");

		PageHost host = Track(registry.CreatePage(viewModel, services));
		Push(stack, host);

		return Task.CompletedTask;
	}

	public Task PushViewAsync<TView>() where TView : ContentView =>
		PushViewAsync(typeof(TView));

	public Task PushViewAsync(
		Type view)
	{
		if (activeStack() is not UINavigationController stack)
			throw new InvalidOperationException("There is no navigation stack to push onto.");

		PageHost host = Track(registry.CreatePage(view, services));
		Push(stack, host);

		return Task.CompletedTask;
	}

	public Task PushViewAsync(
		ContentView page)
	{
		if (activeStack() is not UINavigationController stack)
			throw new InvalidOperationException("There is no navigation stack to push onto.");

		stack.PushViewController(Host(page), true);

		return Task.CompletedTask;
	}

	public Task PopAsync()
	{
		if (activeStack() is UINavigationController stack)
			stack.PopViewController(true);
		else
			logger.LogWarning("Failed to pop because no navigation stack is active.");

		Prune();

		return Task.CompletedTask;
	}

	public Task PopToRootAsync()
	{
		if (activeStack() is UINavigationController stack)
			stack.PopToRootViewController(true);
		else
			logger.LogWarning("Failed to pop to root because no navigation stack is active.");

		Prune();

		return Task.CompletedTask;
	}


	UINavigationController ColumnStack(
		SplitViewColumn column) =>
		columnStack(column) switch
		{
			UINavigationController stack => stack,
			_ => throw new InvalidOperationException($"There is no active split view with a navigable '{column}' column.")
		};

	public Task PushAsync<TViewModel>(
		SplitViewColumn column) where TViewModel : class =>
		PushAsync(column, registry.CreateViewModel(typeof(TViewModel), services));

	public Task PushAsync(
		SplitViewColumn column,
		Type viewModel) =>
		PushAsync(column, registry.CreateViewModel(viewModel, services));

	public Task PushAsync(
		SplitViewColumn column,
		object viewModel)
	{
		UINavigationController stack = ColumnStack(column);
		PageHost host = Track(registry.CreatePage(viewModel, services));
		Push(stack, host);

		return Task.CompletedTask;
	}

	public Task PushViewAsync<TView>(
		SplitViewColumn column) where TView : ContentView =>
		PushViewAsync(column, typeof(TView));

	public Task PushViewAsync(
		SplitViewColumn column,
		Type view)
	{
		UINavigationController stack = ColumnStack(column);
		PageHost host = Track(registry.CreatePage(view, services));
		Push(stack, host);

		return Task.CompletedTask;
	}

	public Task PushViewAsync(
		SplitViewColumn column,
		ContentView page)
	{
		UINavigationController stack = ColumnStack(column);
		stack.PushViewController(Host(page), true);

		return Task.CompletedTask;
	}

	public Task PopAsync(
		SplitViewColumn column)
	{
		ColumnStack(column).PopViewController(true);
		Prune();

		return Task.CompletedTask;
	}

	public Task PopToRootAsync(
		SplitViewColumn column)
	{
		ColumnStack(column).PopToRootViewController(true);
		Prune();

		return Task.CompletedTask;
	}


	public Task PresentAsync<TViewModel>(
		ModalStyle style) where TViewModel : class =>
		PresentAsync(registry.CreateViewModel(typeof(TViewModel), services), style);

	public Task PresentAsync(
		Type viewModel,
		ModalStyle style) =>
		PresentAsync(registry.CreateViewModel(viewModel, services), style);

	public Task PresentAsync(
		object viewModel,
		ModalStyle style) =>
		PresentCore(Track(registry.CreatePage(viewModel, services)), style);

	public Task PresentViewAsync<TView>(
		ModalStyle style) where TView : ContentView =>
		PresentViewAsync(typeof(TView), style);

	public Task PresentViewAsync(
		Type view,
		ModalStyle style) =>
		PresentCore(Track(registry.CreatePage(view, services)), style);

	public Task PresentViewAsync(
		ContentView page,
		ModalStyle style) =>
		PresentCore(Host(page), style);

	public Task DismissAsync()
	{
		TaskCompletionSource completion = new();

		if (Top() is UIViewController top)
		{
			top.DismissViewController(true, () =>
			{
				Prune();
				completion.SetResult();
			});
		}
		else
		{
			logger.LogWarning("Failed to dismiss because no active view controller is available.");
			completion.SetResult();
		}

		return completion.Task;
	}

	public Task<bool> TryDismissAsync<TViewModel>() where TViewModel : class =>
		TryDismissAsync(typeof(TViewModel));

	public Task<bool> TryDismissAsync(
		Type viewModel)
	{
		ArgumentNullException.ThrowIfNull(viewModel);

		return TryDismissAsyncCore(
			host => viewModel.IsInstanceOfType(host.Page?.BindingContext));
	}

	public Task<bool> TryDismissAsync(
		object viewModel) =>
		viewModel is null
			? Task.FromResult(false)
			: TryDismissAsyncCore(
				host => ReferenceEquals(host.Page?.BindingContext, viewModel));

	public Task<bool> TryDismissViewAsync<TView>() where TView : ContentView =>
		TryDismissViewAsync(typeof(TView));

	public Task<bool> TryDismissViewAsync(
		Type view)
	{
		ArgumentNullException.ThrowIfNull(view);

		return TryDismissAsyncCore(
			host => view.IsInstanceOfType(host.Page));
	}

	public Task<bool> TryDismissViewAsync(
		ContentView page) =>
		page is null
			? Task.FromResult(false)
			: TryDismissAsyncCore(
				host => ReferenceEquals(host.Page, page));

	Task<bool> TryDismissAsyncCore(
		Func<PageHost, bool> matches)
	{
		if (TopPresentedHost() is not PageHost host
			|| !matches(host)
			|| host.NavigationController is not UINavigationController wrapper)
			return Task.FromResult(false);

		TaskCompletionSource<bool> completion = new();
		wrapper.DismissViewController(true, () =>
		{
			Prune();
			completion.SetResult(true);
		});

		return completion.Task;
	}


	public Task OpenUrlAsync(
		string url)
		=> OpenUrlAsync(url, ModalStyle.Automatic);


	public Task OpenUrlAsync(
		string url,
		ModalStyle style,
		bool entersReaderIfAvailable = false,
		bool barCollapsingEnabled = true,
		SafariDismissButtonStyle dismissButtonStyle = SafariDismissButtonStyle.Close)
	{
		if (NSUrl.FromString(url) is not { Scheme: "http" or "https" } address)
			throw new ArgumentException($"'{url}' is not an http or https address.", nameof(url));

		SFSafariViewControllerConfiguration configuration = new()
		{
			EntersReaderIfAvailable = entersReaderIfAvailable,
			BarCollapsingEnabled = barCollapsingEnabled
		};

		SFSafariViewController browser = new(address, configuration)
		{
			DismissButtonStyle = NativeDismissButtonStyle(dismissButtonStyle)
		};

		return PresentSafari(browser, style);
	}
	public Task AlertAsync(
		string title,
		string message,
		string dismiss = "OK")
	{
		TaskCompletionSource completion = new();

		UIAlertController alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);
		alert.AddAction(UIAlertAction.Create(dismiss, UIAlertActionStyle.Default, _ => completion.SetResult()));

		Present(alert, completion);

		return completion.Task;
	}

	public Task<bool> ConfirmAsync(
		string title,
		string message,
		string accept = "OK",
		string cancel = "Cancel",
		bool destructive = false)
	{
		TaskCompletionSource<bool> completion = new();

		UIAlertController alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);
		alert.AddAction(UIAlertAction.Create(cancel, UIAlertActionStyle.Cancel, _ => completion.SetResult(false)));
		alert.AddAction(UIAlertAction.Create(accept, destructive ? UIAlertActionStyle.Destructive : UIAlertActionStyle.Default, _ => completion.SetResult(true)));

		Present(alert, completion);

		return completion.Task;
	}

	public Task<string?> PromptAsync(
		string title,
		string message,
		string placeholder = "",
		string text = "",
		string accept = "OK",
		string cancel = "Cancel",
		bool destructive = false)
	{
		TaskCompletionSource<string?> completion = new();

		UIAlertController alert = UIAlertController.Create(title, message, UIAlertControllerStyle.Alert);

		alert.AddTextField(field =>
		{
			field.Placeholder = placeholder;
			field.Text = text;
		});

		alert.AddAction(UIAlertAction.Create(cancel, UIAlertActionStyle.Cancel, _ => completion.SetResult(null)));
		alert.AddAction(UIAlertAction.Create(accept, destructive ? UIAlertActionStyle.Destructive : UIAlertActionStyle.Default, _ =>
			completion.SetResult(alert.TextFields.FirstOrDefault()?.Text ?? "")));

		Present(alert, completion);

		return completion.Task;
	}

	public Task<string?> SelectAsync(
		string title,
		string cancel = "Cancel",
		params DialogOption[] options)
	{
		TaskCompletionSource<string?> completion = new();

		UIAlertController sheet = UIAlertController.Create(title, null, UIAlertControllerStyle.ActionSheet);

		foreach (DialogOption option in options)
		{
			sheet.AddAction(UIAlertAction.Create(
				option.Text,
				option.IsDestructive ? UIAlertActionStyle.Destructive : UIAlertActionStyle.Default,
				_ => completion.SetResult(option.Text)));
		}

		sheet.AddAction(UIAlertAction.Create(cancel, UIAlertActionStyle.Cancel, _ => completion.SetResult(null)));

		Present(sheet, completion);

		return completion.Task;
	}
}
