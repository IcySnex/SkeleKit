namespace SkeleKit;

internal static class TraitChanges
{
	/// <summary>
	/// Invokes <paramref name="changed"/> with <paramref name="owner"/> whenever the preferred Dynamic Type size changes.
	/// </summary>
	/// <remarks>
	/// Before iOS 17 views can't register for single traits, so the app-wide notification is observed instead.
	/// It only holds the owner weakly and unsubscribes itself once the owner is gone.
	/// </remarks>
	internal static void ObserveContentSize<TOwner>(
		this UIView view,
		TOwner owner,
		Action<TOwner> changed) where TOwner : class
	{
		WeakReference<TOwner> target = new(owner);

		if (OperatingSystem.IsIOSVersionAtLeast(17))
		{
			view.RegisterForTraitChanges([typeof(UITraitPreferredContentSizeCategory)], (_, _) =>
			{
				if (target.TryGetTarget(out TOwner? alive))
					changed(alive);
			});
			return;
		}

		NSObject? token = null;
		token = UIApplication.Notifications.ObserveContentSizeCategoryChanged((_, _) =>
		{
			if (target.TryGetTarget(out TOwner? alive))
				changed(alive);
			else
				token?.Dispose();
		});
	}
}
