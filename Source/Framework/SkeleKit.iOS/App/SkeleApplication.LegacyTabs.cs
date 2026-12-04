using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SkeleKit;

// Before iOS 18 a tab bar is a flat list of view controllers: there is no sidebar, no groups and
// no customizable placements. Groups contribute their children as regular tabs, Search and Bubble
// become regular tabs, and hidden or sidebar-only destinations stay off the bar until selected in code.
public partial class SkeleApplication
{
	sealed class LegacyTabsDelegate : UITabBarControllerDelegate
	{
		readonly SkeleApplication? app;

		public LegacyTabsDelegate(
			SkeleApplication app)
		{
			this.app = app;
		}

		public LegacyTabsDelegate(
			ObjCRuntime.NativeHandle handle) : base(handle)
		{ }


		public override bool ShouldSelectViewController(
			UITabBarController tabBarController,
			UIViewController viewController)
		{
			if (app is null)
				return true;

			if (ReferenceEquals(viewController, app.legacyActionTab))
			{
				CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => app.BubbleAction?.Invoke());
				return false;
			}

			if (ReferenceEquals(tabBarController.SelectedViewController, viewController))
			{
				HandleReselect(tabBarController);
				return true;
			}

			app.BeginTabSelection();

			return true;
		}

		public override void ViewControllerSelected(
			UITabBarController tabBarController,
			UIViewController viewController) =>
			app?.ConcealHiddenTabs(tabBarController);
	}


	readonly Dictionary<string, UIViewController> legacyHiddenTabs = [];
	UIViewController? legacyActionTab;
	LegacyTabsDelegate? legacyTabsDelegate;


	UITabBarController BuildLegacyTabs()
	{
		if (tabsBuilder?.SidebarConfiguration is not null)
			Services.GetRequiredService<ILogger<SkeleApplication>>()
				.LogInformation("The tab sidebar requires iOS 18; showing a tab bar instead.");

		List<UIViewController> tabs = [];

		void Place(
			UIViewController content,
			string title,
			UITabBarItem item,
			PageHost? root,
			TabPlacement placement)
		{
			content.TabBarItem = item;

			// the root page shares the tab's item, so its badge lands on the tab
			if (root is not null)
			{
				root.TabBarItem = item;
				root.Page?.ApplyTabBadge();
			}

			if (placement is TabPlacement.Hidden or TabPlacement.SidebarOnly)
				legacyHiddenTabs[title] = content;
			else
				tabs.Add(content);
		}

		void Add(
			TabsBuilder.Node node)
		{
			switch (node)
			{
				case TabsBuilder.GroupNode group:
					foreach (TabsBuilder.Node child in group.Children)
						Add(child);
					break;

				case TabsBuilder.SplitLeaf leaf:
					(SkeleSplit split, Dictionary<SplitViewColumn, PageHost> hosts) = CreateSplit(leaf.Split);
					hosts.TryGetValue(leaf.Split.NavigationTarget, out PageHost? navigationRoot);

					Place(split, leaf.Title, Item(leaf.Title, leaf.Icon), navigationRoot, leaf.Placement);
					break;

				case TabsBuilder.Leaf leaf:
					SkeleStack stack = CreateStack(leaf.View);

					Place(stack, leaf.Title, Item(leaf.Title, leaf.Icon), RootOf(stack), leaf.Placement);
					break;
			}
		}

		foreach (TabsBuilder.Node node in tabsBuilder?.Nodes ?? [])
			Add(node);

		if (tabsBuilder?.SearchView is Type searchView)
		{
			SkeleStack stack = CreateStack(searchView);
			PageHost root = RootOf(stack);
			root.LoadViewIfNeeded();

			string title = root.Page?.Title.Value ?? "Search";
			UITabBarItem item = tabsBuilder.SearchBubble
				? new(UITabBarSystemItem.Search, 0)
				: new(title, UIImage.GetSystemImage("magnifyingglass"), 0);

			Place(stack, title, item, root, TabPlacement.Default);
		}
		else if (tabsBuilder?.BubbleView is Type bubbleView)
		{
			SkeleStack stack = CreateStack(bubbleView);

			Place(stack, tabsBuilder.BubbleTitle!, Item(tabsBuilder.BubbleTitle!, tabsBuilder.BubbleIcon), RootOf(stack), TabPlacement.Default);
		}
		else if (tabsBuilder?.BubbleFactory is Func<IServiceProvider, Action> action)
		{
			BubbleAction = action(Services);
			legacyActionTab = new();

			Place(legacyActionTab, tabsBuilder.BubbleTitle!, Item(tabsBuilder.BubbleTitle!, tabsBuilder.BubbleIcon), null, TabPlacement.Default);
		}

		UITabBarController controller = new();
		controller.SetViewControllers([.. tabs], false);

		legacyTabsDelegate = new(this);
		controller.Delegate = legacyTabsDelegate;

		return controller;
	}

	static UITabBarItem Item(
		string title,
		ImageSource? icon) =>
		new(title, icon?.ResolveLocal(), 0);

	static PageHost RootOf(
		UINavigationController stack) =>
		(PageHost)stack.ViewControllers![0];

	bool SelectLegacyTab(
		UITabBarController tabs,
		string title)
	{
		UIViewController[] visible = tabs.ViewControllers ?? [];

		if (visible.FirstOrDefault(controller => controller.TabBarItem.Title == title) is UIViewController tab)
		{
			tabs.SelectedViewController = tab;
			return true;
		}

		if (!legacyHiddenTabs.TryGetValue(title, out UIViewController? hidden))
			return false;

		// a hidden destination joins the bar while it is selected
		tabs.SetViewControllers([.. visible, hidden], false);
		tabs.SelectedViewController = hidden;

		return true;
	}

	void ConcealHiddenTabs(
		UITabBarController tabs)
	{
		UIViewController[] all = tabs.ViewControllers ?? [];
		UIViewController[] kept =
		[
			.. all.Where(controller => ReferenceEquals(controller, tabs.SelectedViewController)
				|| !legacyHiddenTabs.ContainsValue(controller))
		];

		if (kept.Length != all.Length)
			tabs.SetViewControllers(kept, true);
	}
}
