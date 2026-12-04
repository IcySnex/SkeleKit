namespace SkeleKit;

internal static class KeyWindow
{
	/// <summary>
	/// The key window across the app's connected scenes, or null before one exists.
	/// </summary>
	internal static UIWindow? Current =>
		UIApplication.SharedApplication.ConnectedScenes
			.OfType<UIWindowScene>()
			.SelectMany(scene => scene.Windows)
			.FirstOrDefault(window => window.IsKeyWindow);
}
