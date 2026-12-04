using System.Runtime.InteropServices;
using ObjCRuntime;

namespace SkeleKit;

// Before iOS 16 UIKit only offers the medium and large detents publicly. The fixed-height detents it builds
// those from are reachable through a private factory, which lets content and custom heights work there too.
// Where the factory is missing, every detent rounds to the closer system detent instead.
internal static class LegacyDetents
{
	[DllImport(Constants.ObjectiveCLibrary)]
	static extern IntPtr class_getClassMethod(
		IntPtr cls,
		IntPtr selector);

	[DllImport(Constants.ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
	static extern IntPtr CreateHeightDetent(
		IntPtr cls,
		IntPtr selector,
		IntPtr identifier,
		nfloat height);


	static readonly IntPtr DetentClass = Class.GetHandle(typeof(UISheetPresentationControllerDetent));
	static readonly IntPtr HeightFactory = Selector.GetHandle("_detentWithIdentifier:constant:");

	internal static readonly bool SupportsHeights = class_getClassMethod(DetentClass, HeightFactory) != IntPtr.Zero;


	internal static UISheetPresentationControllerDetent Height(
		string identifier,
		double height)
	{
		using NSString name = new(identifier);

		return Runtime.GetNSObject<UISheetPresentationControllerDetent>(
			CreateHeightDetent(DetentClass, HeightFactory, name.Handle, (nfloat)height))!;
	}
}
