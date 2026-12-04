using System.Runtime.Versioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Symbols;

namespace SkeleKit;

/// <summary>
/// Displays an image from a symbol, bundle asset, or URL.
/// </summary>
public class Image : Control
{
	internal static IImageLoader Loader { get; set; } = new HttpImageLoader();
	internal static ILogger<Image>? Logger => field ??= SkeleApplication.Current?.Services.GetRequiredService<ILogger<Image>>();


	CancellationTokenSource? loadCancellation;
	UIImage? displayed;


	UIImageView Ui => (UIImageView)Native;


	/// <summary>
	/// Where the image is loaded from.
	/// </summary>
	/// <remarks>
	/// URL sources load asynchronously, so give them an explicit Width/Height.
	/// </remarks>
	public Bindable<ImageSource?> Source
	{
		get => source;
		set => sourceBinding = Register(sourceBinding, value, value => Set(ref source, value, ApplySource));
	}
	ImageSource? source;
	Binding<ImageSource?>? sourceBinding;

	/// <summary>
	/// A symbol or bundle image shown while a URL source is still loading, or null for none.
	/// </summary>
	public Bindable<ImageSource?> Placeholder
	{
		get => placeholder;
		set => placeholderBinding = Register(placeholderBinding, value, value => Set(ref placeholder, value, ApplySource, affectsMeasure: false));
	}
	ImageSource? placeholder;
	Binding<ImageSource?>? placeholderBinding;

	/// <summary>
	/// A symbol or bundle image shown when a URL source fails to load, or null to keep the placeholder.
	/// </summary>
	public Bindable<ImageSource?> Fallback
	{
		get => fallback;
		set => fallbackBinding = Register(fallbackBinding, value, value => Set(ref fallback, value, ApplySource, affectsMeasure: false));
	}
	ImageSource? fallback;
	Binding<ImageSource?>? fallbackBinding;

	/// <summary>
	/// Whether a URL image cross-dissolves in once it arrives, instead of popping.
	/// </summary>
	public bool FadesIn
	{
		get => fadesIn;
		set => Set(ref fadesIn, value, affectsMeasure: false);
	}
	bool fadesIn;

	/// <summary>
	/// How the image is scaled to fill its bounds.
	/// </summary>
	public Stretch Stretch
	{
		get => stretch;
		set => Set(ref stretch, value, ApplyStretch, affectsMeasure: false);
	}
	Stretch stretch = Stretch.Uniform;

	/// <summary>
	/// A value from 0 to 1 driving a variable symbol's layers, such as a wifi or speaker level, or NaN for none.
	/// </summary>
	public Bindable<double> SymbolValue
	{
		get => symbolValue;
		set => symbolValueBinding = Register(symbolValueBinding, value, value => Set(ref symbolValue, value, ApplySource, affectsMeasure: false));
	}
	double symbolValue = double.NaN;
	Binding<double>? symbolValueBinding;

	/// <summary>
	/// An ambient effect the symbol performs continuously while set.
	/// </summary>
	/// <remarks>
	/// Symbol effects need iOS 18; earlier versions show the symbol without animation.
	/// </remarks>
	public Bindable<SymbolEffect> SymbolEffect
	{
		get => symbolEffect;
		set => symbolEffectBinding = Register(symbolEffectBinding, value, value => Set(ref symbolEffect, value, ApplySymbolEffect, affectsMeasure: false));
	}
	SymbolEffect symbolEffect;
	Binding<SymbolEffect>? symbolEffectBinding;


	void ApplyStretch()
	{
		Ui.ContentMode = stretch switch
		{
			Stretch.None => UIViewContentMode.Center,
			Stretch.Fill => UIViewContentMode.ScaleToFill,
			Stretch.UniformToFill => UIViewContentMode.ScaleAspectFill,
			_ => UIViewContentMode.ScaleAspectFit
		};

		// aspect-fill spills outside the frame
		if (stretch is Stretch.UniformToFill)
			Ui.ClipsToBounds = true;
	}

	void ApplySymbolEffect()
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(18))
			return;

		Ui.RemoveAllSymbolEffects();

		if (symbolEffect is SkeleKit.SymbolEffect.None)
			return;

		Ui.AddSymbolEffect(
			Effect(symbolEffect),
			NSSymbolEffectOptions.Create(NSSymbolEffectOptionsRepeatBehavior.CreateContinuous()),
			animated: true);
	}

	void ApplySource()
	{
		CancelLoad();

		if (source is not ImageSource current)
		{
			Show(null, animated: false);
			return;
		}

		if (current.Kind is not ImageSourceKind.Url)
		{
			Show(ResolveSync(current), animated: false);
			return;
		}

		Show(placeholder is ImageSource waiting ? ResolveSync(waiting) : null, animated: false);
		loadCancellation = new();

		LoadUrlAsync(current, loadCancellation.Token);
	}

	void Show(
		UIImage? image,
		bool animated)
	{
		displayed = image;

		UIImage? rendered = LocalTint is not null
			? image?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate)
			: image;

		if (animated && fadesIn)
			UIView.Transition(Ui, 0.3, UIViewAnimationOptions.TransitionCrossDissolve, () => Ui.Image = rendered, static () => { });
		else
			Ui.Image = rendered;
	}

	void CancelLoad()
	{
		loadCancellation?.Cancel();
		loadCancellation?.Dispose();
		loadCancellation = null;
	}

	UIImage? ResolveSync(
		ImageSource source) =>
		source.Kind switch
		{
			ImageSourceKind.Symbol or ImageSourceKind.Auto => source.ResolveLocal(symbolValue),
			ImageSourceKind.Url => throw new InvalidOperationException("A URL source must be loaded asynchronously."),
			_ => source.ResolveLocal()
		};

	[SupportedOSPlatform("ios18.0")]
	static NSSymbolEffect Effect(
		SymbolEffect effect) =>
		effect switch
		{
			SkeleKit.SymbolEffect.Bounce => NSSymbolBounceEffect.Create(),
			SkeleKit.SymbolEffect.Pulse => NSSymbolPulseEffect.Create(),
			SkeleKit.SymbolEffect.VariableColor => NSSymbolVariableColorEffect.Create(),
			SkeleKit.SymbolEffect.Breathe => NSSymbolBreatheEffect.Create(),
			SkeleKit.SymbolEffect.Wiggle => NSSymbolWiggleEffect.Create(),
			_ => NSSymbolRotateEffect.Create()
		};

	// ReSharper disable once AsyncVoidMethod
	async void LoadUrlAsync(
		ImageSource source,
		CancellationToken cancellationToken)
	{
		UIImage? image = null;
		try
		{
			image = await Loader.LoadAsync(source.Value, cancellationToken);
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception exception)
		{
			Logger?.LogWarning(exception, "The configured image loader threw while loading a remote image.");
		}

		if (cancellationToken.IsCancellationRequested)
			return;

		MainThread.Post(() =>
		{
			// still realized, still same url?
			if (cancellationToken.IsCancellationRequested || !IsRealized)
				return;

			if (this.source is not { Kind: ImageSourceKind.Url } current || current.Value != source.Value)
				return;

			if (image is null)
			{
				// a load can fail without throwing
				if (fallback is ImageSource failed)
					Show(ResolveSync(failed), animated: true);

				return;
			}

			Show(image, animated: true);
			InvalidateMeasure();
		});
	}
	private protected override UIView CreateNative() =>
		new UIImageView();

	private protected override void ApplyProperties()
	{
		ApplyStretch();
		ApplySource();
		ApplySymbolEffect();
	}

	private protected override void OnUnrealized() =>
		CancelLoad();


	internal override void TintChanged()
	{
		if (IsRealized)
			Show(displayed, animated: false);
	}


	/// <summary>
	/// Plays a symbol effect once, on top of any ambient <see cref="SymbolEffect"/>.
	/// </summary>
	/// <param name="effect">The effect to perform.</param>
	/// <remarks>
	/// Symbol effects need iOS 18; earlier versions ignore this call.
	/// </remarks>
	public void PlaySymbolEffect(
		SymbolEffect effect)
	{
		if (!OperatingSystem.IsIOSVersionAtLeast(18) || !IsRealized || effect is SkeleKit.SymbolEffect.None)
			return;

		Ui.AddSymbolEffect(
			Effect(effect),
			NSSymbolEffectOptions.Create(NSSymbolEffectOptionsRepeatBehavior.CreatePeriodic(1)),
			animated: true);
	}
}
