namespace SkeleKit;

/// <summary>
/// A hairline separator view.
/// </summary>
public class Divider : View
{
	/// <summary>
	/// The divider color, or null for the system separator color.
	/// </summary>
	public Bindable<Color?> Color
	{
		get => color;
		set => colorBinding = Register(colorBinding, value, value => Set(ref color, value, ApplyColor, affectsMeasure: false));
	}
	Color? color;
	Binding<Color?>? colorBinding;


	void ApplyColor() =>
		Native.BackgroundColor = color?.ToUIColor() ?? UIColor.Separator;


	private protected override UIView CreateNative()
	{
		UIView view = new();

		// the hairline follows the screen scale; before iOS 17 it is only read on the next measure
		if (OperatingSystem.IsIOSVersionAtLeast(17))
			view.RegisterForTraitChanges([typeof(UITraitDisplayScale)], (_, _) => InvalidateMeasure());

		return view;
	}

	private protected override void ApplyProperties() =>
		ApplyColor();


	/// <inheritdoc/>
	protected override Size MeasureOverride(
		Size availableSize) =>
		new(0, 1.0 / Math.Max(1, Native.TraitCollection.DisplayScale));
}
