using System.Windows.Input;
using CoreAnimation;
using CoreFoundation;
using ObjCRuntime;

namespace SkeleKit;

public abstract partial class View
{
#pragma warning disable CA1822
	/// <summary>
	/// The application's navigator.
	/// </summary>
	/// <remarks>
	/// ViewModels take <see cref="INavigator"/> by constructor instead.
	/// </remarks>
	protected INavigator Navigator => SkeleApplication.Current?.Navigator ?? throw new InvalidOperationException("There is no running application.");

	/// <summary>
	/// The application's share sheet.
	/// </summary>
	/// <remarks>
	/// ViewModels take <see cref="ISharer"/> by constructor instead.
	/// </remarks>
	protected ISharer Sharer => SkeleApplication.Current?.Sharer ?? throw new InvalidOperationException("There is no running application.");

	/// <summary>
	/// The application's photo and document pickers.
	/// </summary>
	/// <remarks>
	/// ViewModels take <see cref="ISystemPicker"/> by constructor instead.
	/// </remarks>
	protected ISystemPicker SystemPicker => SkeleApplication.Current?.SystemPicker ?? throw new InvalidOperationException("There is no running application.");

	/// <summary>
	/// The application's haptic feedback service.
	/// </summary>
	/// <remarks>
	/// ViewModels take <see cref="IHaptics"/> by constructor instead.
	/// </remarks>
	protected IHaptics Haptics => SkeleApplication.Current?.Haptics ?? throw new InvalidOperationException("There is no running application.");

	/// <summary>
	/// The application's mail composer.
	/// </summary>
	/// <remarks>
	/// ViewModels take <see cref="IMailer"/> by constructor instead.
	/// </remarks>
	protected IMailer Mailer => SkeleApplication.Current?.Mailer ?? throw new InvalidOperationException("There is no running application.");
#pragma warning restore CA1822


	// ReSharper disable once RedundantAssignment
	static partial void GetApplicationTint(
		ref Color? tint) =>
		tint = SkeleApplication.Current?.Theme.Tint;


	static void Run(
		ICommand? command,
		object? parameter)
	{
		if (command is not null && command.CanExecute(parameter))
			command.Execute(parameter);
	}

	static UIAccessibilityTrait Traits(
		AccessibilityTrait traits)
	{
		UIAccessibilityTrait native = UIAccessibilityTrait.None;

		if (traits.HasFlag(AccessibilityTrait.Button))
			native |= UIAccessibilityTrait.Button;
		if (traits.HasFlag(AccessibilityTrait.Link))
			native |= UIAccessibilityTrait.Link;
		if (traits.HasFlag(AccessibilityTrait.Header))
			native |= UIAccessibilityTrait.Header;
		if (traits.HasFlag(AccessibilityTrait.Image))
			native |= UIAccessibilityTrait.Image;
		if (traits.HasFlag(AccessibilityTrait.Selected))
			native |= UIAccessibilityTrait.Selected;
		if (traits.HasFlag(AccessibilityTrait.StaticText))
			native |= UIAccessibilityTrait.StaticText;
		if (traits.HasFlag(AccessibilityTrait.Adjustable))
			native |= UIAccessibilityTrait.Adjustable;
		if (traits.HasFlag(AccessibilityTrait.UpdatesFrequently))
			native |= UIAccessibilityTrait.UpdatesFrequently;
		if (traits.HasFlag(AccessibilityTrait.NotEnabled))
			native |= UIAccessibilityTrait.NotEnabled;
		if (traits.HasFlag(AccessibilityTrait.PlaysSound))
			native |= UIAccessibilityTrait.PlaysSound;
		if (traits.HasFlag(AccessibilityTrait.StartsMediaSession))
			native |= UIAccessibilityTrait.StartsMediaSession;

		return native;
	}

	static UIViewAnimationOptions Options(
		Easing easing) =>
		UIViewAnimationOptions.AllowUserInteraction | easing switch
		{
			Easing.Linear => UIViewAnimationOptions.CurveLinear,
			Easing.EaseIn => UIViewAnimationOptions.CurveEaseIn,
			Easing.EaseOut => UIViewAnimationOptions.CurveEaseOut,
			_ => UIViewAnimationOptions.CurveEaseInOut
		};

	static UIViewAnimationOptions Options(
		TransitionStyle style) =>
		style switch
		{
			TransitionStyle.FlipFromLeft => UIViewAnimationOptions.TransitionFlipFromLeft,
			TransitionStyle.FlipFromRight => UIViewAnimationOptions.TransitionFlipFromRight,
			TransitionStyle.FlipFromTop => UIViewAnimationOptions.TransitionFlipFromTop,
			TransitionStyle.FlipFromBottom => UIViewAnimationOptions.TransitionFlipFromBottom,
			TransitionStyle.CurlUp => UIViewAnimationOptions.TransitionCurlUp,
			TransitionStyle.CurlDown => UIViewAnimationOptions.TransitionCurlDown,
			_ => UIViewAnimationOptions.TransitionCrossDissolve
		};

	static GestureState StateOf(
		UIGestureRecognizer recognizer) =>
		recognizer.State switch
		{
			UIGestureRecognizerState.Began => GestureState.Began,
			UIGestureRecognizerState.Changed => GestureState.Changed,
			UIGestureRecognizerState.Ended => GestureState.Ended,
			_ => GestureState.Canceled
		};


	readonly List<UIGestureRecognizer> gestures = [];

	UIView? native;

	UITapGestureRecognizer? tapRecognizer;
	UITapGestureRecognizer? doubleTapRecognizer;
	UILongPressGestureRecognizer? longPressRecognizer;
	UILongPressGestureRecognizer? pressRecognizer;
	UIPanGestureRecognizer? panRecognizer;
	UIPinchGestureRecognizer? pinchRecognizer;
	UIRotationGestureRecognizer? rotationRecognizer;

	UIPointerInteraction? pointerInteraction;
	PointerInteractionDelegate? pointerDelegate;

	ContextMenuDelegate? contextMenuDelegate;
	UIContextMenuInteraction? contextMenuInteraction;
	UIAction[]? contextMenuActions;

	UIAccessibilityTrait? defaultTraits;
	CAGradientLayer? gradientLayer;
	UIVisualEffectView? materialView;
	Brush? backgroundOverride;
	SafeAreaEdges barBleedEdges;

	Thickness PageSafeArea
	{
		get
		{
			for (View? view = this; view is not null; view = view.Parent)
			{
				if (view is ContentView page)
					return page.PageSafeArea;
			}

			return Thickness.Zero;
		}
	}


	private protected virtual bool OwnsNative => true;

	private protected virtual bool SupportsLayeredBackground => false;

	internal Thickness BledInsets
	{
		get
		{
			SafeAreaEdges edges = IgnoresSafeArea | barBleedEdges;
			if (edges is SafeAreaEdges.None)
				return Thickness.Zero;

			Thickness insets = PageSafeArea;

			return new(
				edges.HasFlag(SafeAreaEdges.Leading) ? insets.Left : 0,
				edges.HasFlag(SafeAreaEdges.Top) ? insets.Top : 0,
				edges.HasFlag(SafeAreaEdges.Trailing) ? insets.Right : 0,
				edges.HasFlag(SafeAreaEdges.Bottom) ? insets.Bottom : 0);
		}
	}

	internal SafeAreaEdges BarBleedEdges => barBleedEdges;

	internal bool IsBarBleedApplied
	{
		get
		{
			if (barBleedEdges is SafeAreaEdges.None || native is null || ArrangedBounds.Width <= 0)
				return false;

			Thickness page = PageSafeArea;
			double ignoredWidth =
				(IgnoresSafeArea.HasFlag(SafeAreaEdges.Leading) ? page.Left : 0)
				+ (IgnoresSafeArea.HasFlag(SafeAreaEdges.Trailing) ? page.Right : 0);

			return native.Bounds.Width > ArrangedBounds.Width + ignoredWidth + 0.5;
		}
	}

	internal void SetBarBleedEdges(
		SafeAreaEdges edges)
	{
		bool changed = barBleedEdges != edges;
		barBleedEdges = edges;

		if (native is null)
			return;

		// the page already arranged a foreground-sized frame; widen just the native frame now.
		// refresh even when the edge is unchanged: the page safe area may have arrived after
		// the first call, and the next arrange pass keeps the same bleed through ApplyFrame.
		if (ArrangedBounds.Width > 0 || ArrangedBounds.Height > 0)
			ApplyNativeFrame(Bleed(ArrangedBounds));

		if (changed)
			native.SetNeedsLayout();
	}

	internal UIView? BackgroundView => materialView;

	Brush? EffectiveBackground => backgroundOverride ?? background;

	internal UIView ChildHost => materialView is UIVisualEffectView material && EffectiveBackground is Material { Kind: MaterialKind.Glass }
		? material.ContentView
		: Native;


	/// <summary>
	/// The underlying UIKit view, created on first access. Primary escape hatch to UIKit.
	/// </summary>
	public UIView Native => native ??= RealizeCore();

	/// <summary>
	/// Whether the native view has been created yet.
	/// </summary>
	public bool IsRealized => native is not null;

	/// <summary>
	/// Whether this view currently holds keyboard focus.
	/// </summary>
	public bool IsFocused => native?.IsFirstResponder is true;



	UIView RealizeCore()
	{
		native = CreateNative();
		native.TranslatesAutoresizingMaskIntoConstraints = true;

		ApplyVisualState();
		ApplyInteraction();
		ApplyAccessibility();
		ApplyProperties();
		OnBindingContextChanged();
		OnRealized();

		return native;
	}

	Rect Bleed(
		Rect frame)
	{
		Thickness bled = BledInsets;

		return new(
			frame.X - bled.Left,
			frame.Y - bled.Top,
			frame.Width + bled.Left + bled.Right,
			frame.Height + bled.Top + bled.Bottom);
	}

	void DropInteractions()
	{
		DropRecognizer(ref tapRecognizer);
		DropRecognizer(ref doubleTapRecognizer);
		DropRecognizer(ref longPressRecognizer);
		DropRecognizer(ref pressRecognizer);
		DropRecognizer(ref panRecognizer);
		DropRecognizer(ref pinchRecognizer);
		DropRecognizer(ref rotationRecognizer);

		if (contextMenuInteraction is not null)
		{
			native?.RemoveInteraction(contextMenuInteraction);
			contextMenuInteraction.Dispose();
			contextMenuInteraction = null;
		}

		contextMenuDelegate?.Dispose();
		contextMenuDelegate = null;
		contextMenuActions = null;
	}

	void DropRecognizer<T>(
		ref T? recognizer) where T : UIGestureRecognizer
	{
		if (recognizer is null)
			return;

		native?.RemoveGestureRecognizer(recognizer);
		recognizer.Dispose();
		recognizer = null;
	}

	void RequirePanel(
		string fill)
	{
		if (!SupportsLayeredBackground)
		{
			throw new InvalidOperationException(
				$"{fill} background needs a layout container (Border, Overlay, StackPanel, ...); {GetType().Name} draws its own content, which the fill would cover.");
		}
	}

	void SyncGradientFrame(
		LinearGradient? gradient = null)
	{
		if (gradientLayer is null || native is null)
			return;

		gradient ??= EffectiveBackground as LinearGradient;

		if (gradient is null)
			return;

		CATransaction.Begin();
		CATransaction.DisableActions = true;

		gradientLayer.Frame = native.Bounds;
		gradientLayer.StartPoint = ToGradientPoint(gradient, gradient.Start, native.Bounds.Size);
		gradientLayer.EndPoint = ToGradientPoint(gradient, gradient.End, native.Bounds.Size);

		CATransaction.Commit();
	}

	static CGPoint ToGradientPoint(
		LinearGradient gradient,
		Point point,
		CGSize size) =>
		gradient.Units is GradientUnits.Points
			? new(
				size.Width > 0 ? point.X / size.Width : 0,
				size.Height > 0 ? point.Y / size.Height : 0)
			: new(point.X, point.Y);

	void SyncCornerGeometry()
	{
		if (native is null)
			return;

		nfloat radius = (nfloat)ResolveCornerRadius(new(native.Bounds.Width, native.Bounds.Height));
		bool glass = EffectiveBackground is Material { Kind: MaterialKind.Glass } && OperatingSystem.IsIOSVersionAtLeast(26);

		native.Layer.CornerRadius = glass ? 0 : radius;
		native.Layer.CornerCurve = NativeCornerCurve(CornerCurve);

		if (gradientLayer is not null)
		{
			gradientLayer.CornerRadius = radius;
			gradientLayer.CornerCurve = NativeCornerCurve(CornerCurve);
		}

		if (materialView is null)
			return;

		if (glass && OperatingSystem.IsIOSVersionAtLeast(26))
		{
			materialView.Layer.CornerRadius = 0;
			materialView.CornerConfiguration = UICornerConfiguration.CreateUniformCorners(UICornerRadius.CreateFixed(radius));
			materialView.ClipsToBounds = false;
			return;
		}

		materialView.Layer.CornerRadius = radius;
		materialView.Layer.CornerCurve = NativeCornerCurve(CornerCurve);
		materialView.ClipsToBounds = radius > 0;
	}

	static CACornerCurve NativeCornerCurve(
		CornerCurve curve) =>
		curve is CornerCurve.Continuous
			? CACornerCurve.Continuous
			: CACornerCurve.Circular;

	void DropGradient()
	{
		gradientLayer?.RemoveFromSuperLayer();
		gradientLayer?.Dispose();
		gradientLayer = null;
	}

	void DropMaterial()
	{
		materialView?.RemoveFromSuperview();
		materialView?.Dispose();
		materialView = null;
	}

	partial void ApplyIfRealized(
		Action apply)
	{
		if (native is not null)
			apply();
	}

	partial void RequestLayout()
	{
		native?.SetNeedsLayout();

		if (this is ContentView { Host: PageHost host })
			host.ContentMeasureInvalidated();

		if (native?.Superview is SkeleHeader header)
			header.ContentMeasureInvalidated();
	}

	void ApplyContextMenu()
	{
		if (native is null || ContextMenu.Count == 0 || contextMenuInteraction is not null)
			return;

		contextMenuDelegate = new(this);
		contextMenuInteraction = new(contextMenuDelegate);

		native.AddInteraction(contextMenuInteraction);
	}

	void ApplyGestures()
	{
		// ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
		foreach (UIGestureRecognizer gesture in gestures.Where(gesture => gesture.View is null))
			native?.AddGestureRecognizer(gesture);
	}

	void ApplyBackground()
	{
		if (native is null)
			return;

		switch (EffectiveBackground)
		{
			case SolidBrush solid:
				DropGradient();
				DropMaterial();

				native.BackgroundColor = solid.Color.ToUIColor();
				break;

			case LinearGradient gradient:
				DropMaterial();
				RequirePanel("A gradient");

				native.BackgroundColor = gradient.Underlay?.ToUIColor() ?? UIColor.Clear;
				ApplyGradient(gradient);
				break;

			case Material material:
				DropGradient();
				RequirePanel("A material");

				native.BackgroundColor = UIColor.Clear;
				ApplyMaterial(material);
				break;

			// no brush leaves the native background alone: a control paints its own
			default:
				DropGradient();
				DropMaterial();
				break;
		}

		ChildHostChanged();
	}

	// UIKit cells drive this from their native highlighted/selected configuration state. Keeping
	// the override out of Background preserves the view's declared normal appearance.
	internal void SetBackgroundOverride(
		Brush? background)
	{
		if (ReferenceEquals(backgroundOverride, background))
			return;

		bool clearsToNativeDefault = background is null && Background is null;
		backgroundOverride = background;

		if (clearsToNativeDefault && native is not null)
			native.BackgroundColor = UIColor.Clear;

		ApplyVisualState();
	}

	void ApplyShadow()
	{
		if (native is null)
			return;

		if (Shadow is not Shadow shadow)
		{
			native.Layer.ShadowOpacity = 0;
			return;
		}

		native.Layer.ShadowOpacity = (float)shadow.Opacity;
		native.Layer.ShadowRadius = (nfloat)shadow.Radius;
		native.Layer.ShadowOffset = new(shadow.OffsetX, shadow.OffsetY);
		native.Layer.ShadowColor = (shadow.Color ?? Colors.Black).ToUIColor().CGColor;
	}

	void ApplyGradient(
		LinearGradient gradient)
	{
		// negative z keeps the fill under the children even if the sublayer order shifts
		gradientLayer ??= new() { ZPosition = -1 };

		if (gradientLayer.SuperLayer is null)
			native!.Layer.InsertSublayer(gradientLayer, 0);

		CGColor[] colors = new CGColor[gradient.Stops.Count];
		NSNumber[] locations = new NSNumber[gradient.Stops.Count];

		for (int index = 0; index < gradient.Stops.Count; index++)
		{
			GradientStop stop = gradient.Stops[index];

			colors[index] = stop.Color.ToUIColor().CGColor;
			locations[index] = NSNumber.FromDouble(stop.Offset);
		}

		gradientLayer.Colors = colors;
		gradientLayer.Locations = locations;

		SyncGradientFrame(gradient);
	}

	void ApplyMaterial(
		Material material)
	{
		UIVisualEffect effect = material.Kind is MaterialKind.Glass && OperatingSystem.IsIOSVersionAtLeast(26)
			? new UIGlassEffect { Interactive = true }
			: UIBlurEffect.FromStyle(material.Kind switch
			{
				MaterialKind.UltraThin => UIBlurEffectStyle.SystemUltraThinMaterial,
				MaterialKind.Thin => UIBlurEffectStyle.SystemThinMaterial,
				MaterialKind.Thick => UIBlurEffectStyle.SystemThickMaterial,
				MaterialKind.Chrome or MaterialKind.Glass => UIBlurEffectStyle.SystemChromeMaterial,
				_ => UIBlurEffectStyle.SystemMaterial
			});

		if (materialView is null)
		{
			materialView = new(effect)
			{
				Frame = native!.Bounds,
				AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight,

				// interactive glass lights up under the finger, so it has to receive touches
				UserInteractionEnabled = material.Kind is MaterialKind.Glass
			};

			native.InsertSubview(materialView, 0);
		}
		else
			materialView.Effect = effect;

	}

	partial void ApplyFrame(
		Rect frame) =>
		ApplyNativeFrame(Bleed(frame));

	internal void ApplyHostFrame(
		Rect frame) =>
		ApplyNativeFrame(frame);

	void ApplyNativeFrame(
		Rect frame)
	{
		if (native is null)
			return;

		CGRect current = native.Bounds;
		CGRect next = new(frame.X, frame.Y, frame.Width, frame.Height);
		bool resized = current.Size != next.Size;

		// a view without a place yet appears at it, inside an animation it would fly in from the parent's corner
		if (current.Size == CGSize.Empty && resized && UIView.AnimationsEnabled && UIView.InheritedAnimationDuration > 0)
		{
			UIView.PerformWithoutAnimation(() => ApplyNativeFrame(frame));
			return;
		}

		// always bounds+center, never Frame: an animation can leave the native transform non-identity
		// while the model reads as untransformed, and setting Frame under a transform is undefined.
		// The origin stays — a scroll view keeps its content offset there
		native.Bounds = new(current.X, current.Y, next.Width, next.Height);
		native.Center = new(next.X + next.Width / 2, next.Y + next.Height / 2);

		if (resized)
		{
			SyncGradientFrame();
			SyncCornerGeometry();
			native.SetNeedsLayout();

			// the pivot offset scales with the bounds, so a resize re-bakes it into the transform
			ApplyTransform();
		}
	}

	partial void CancelAnimationsCore() =>
		native?.Layer.RemoveAllAnimations();

	partial void ApplyInteractionCore()
	{
		if (native is null)
			return;

		ApplyGestures();
		ApplyContextMenu();

		native.UserInteractionEnabled = isEnabled;

		if (tapCommand is not null && tapRecognizer is null)
		{
			tapRecognizer = new(() => Run(tapCommand, TapCommandParameter));
			native.AddGestureRecognizer(tapRecognizer);
		}

		if (doubleTapCommand is not null && doubleTapRecognizer is null)
		{
			doubleTapRecognizer = new(() => Run(doubleTapCommand, DoubleTapCommandParameter)) { NumberOfTapsRequired = 2 };
			native.AddGestureRecognizer(doubleTapRecognizer);

			// a single tap must wait, or it fires on the double's first tap
			tapRecognizer?.RequireGestureRecognizerToFail(doubleTapRecognizer);
		}

		if (longPressCommand is not null && longPressRecognizer is null)
		{
			UILongPressGestureRecognizer recognizer = null!;
			recognizer = new(() =>
			{
				if (recognizer.State is UIGestureRecognizerState.Began)
					Run(longPressCommand, LongPressCommandParameter);
			});

			longPressRecognizer = recognizer;
			native.AddGestureRecognizer(recognizer);
		}

		longPressRecognizer?.MinimumPressDuration = LongPressDuration;

		if (pressed is not null && pressRecognizer is null)
		{
			UILongPressGestureRecognizer recognizer = null!;
			recognizer = new PassivePressGestureRecognizer(() =>
			{
				switch (recognizer.State)
				{
					case UIGestureRecognizerState.Began:
						pressed?.Invoke(true);
						break;
					case UIGestureRecognizerState.Ended or UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed:
						pressed?.Invoke(false);
						break;
				}
			});

			// zero duration turns it into a touch-down tracker; not canceling keeps child controls live
			recognizer.MinimumPressDuration = 0;
			recognizer.CancelsTouchesInView = false;

			pressRecognizer = recognizer;
			native.AddGestureRecognizer(recognizer);
		}

		if (panned is not null && panRecognizer is null)
		{
			UIPanGestureRecognizer recognizer = null!;
			recognizer = new(() =>
			{
				// measured in the parent: the view's own space rotates and scales under the gesture
				CGPoint translation = recognizer.TranslationInView(recognizer.View.Superview);
				CGPoint velocity = recognizer.VelocityInView(recognizer.View.Superview);

				panned?.Invoke(new(
					StateOf(recognizer),
					new(translation.X, translation.Y),
					new(velocity.X, velocity.Y)));
			});

			panRecognizer = recognizer;
			native.AddGestureRecognizer(recognizer);
		}

		if (pinched is not null && pinchRecognizer is null)
		{
			UIPinchGestureRecognizer recognizer = null!;
			recognizer = new(() =>
				pinched?.Invoke(new(
					StateOf(recognizer),
					recognizer.Scale,
					recognizer.Velocity)));

			pinchRecognizer = recognizer;
			native.AddGestureRecognizer(recognizer);
		}

		if (rotated is not null && rotationRecognizer is null)
		{
			UIRotationGestureRecognizer recognizer = null!;
			recognizer = new(() =>
				rotated?.Invoke(new(
					StateOf(recognizer),
					recognizer.Rotation * 180 / Math.PI,
					recognizer.Velocity * 180 / Math.PI)));

			rotationRecognizer = recognizer;
			native.AddGestureRecognizer(recognizer);
		}

		tapRecognizer?.Enabled = tapCommand is not null && isEnabled;
		doubleTapRecognizer?.Enabled = doubleTapCommand is not null && isEnabled;
		longPressRecognizer?.Enabled = longPressCommand is not null && isEnabled;
		pressRecognizer?.Enabled = pressed is not null && isEnabled;
		panRecognizer?.Enabled = panned is not null && isEnabled;
		pinchRecognizer?.Enabled = pinched is not null && isEnabled;
		rotationRecognizer?.Enabled = rotated is not null && isEnabled;

		// a hovered pointer picks up the effect through the delegate, which reads the live PointerEffect
		if (PointerEffect is not PointerEffect.None && pointerInteraction is null)
		{
			pointerDelegate = new(this);
			pointerInteraction = new(pointerDelegate);
			native.AddInteraction(pointerInteraction);
		}
	}

	partial void ApplyAccessibilityCore()
	{
		if (native is null)
			return;

		// null falls back to the control's own default (a UILabel reads its text)
		native.AccessibilityLabel = accessibilityLabel;
		native.AccessibilityHint = accessibilityHint;
		native.AccessibilityValue = accessibilityValue;
		native.AccessibilityIdentifier = accessibilityIdentifier;

		defaultTraits ??= native.AccessibilityTraits;
		native.AccessibilityTraits = defaultTraits.Value | Traits(accessibilityTraits);

		if (isAccessibilityElement is bool element)
			native.IsAccessibilityElement = element;
	}

	partial void ApplyVisualStateCore()
	{
		if (native is null)
			return;

		native.Hidden = !isVisible;
		native.Alpha = (nfloat)opacity;

		// local only: nil lets UIKit inherit down the native tree
		native.TintColor = LocalTint?.ToUIColor();

		ApplyBackground();

		// a clipped layer cannot draw a shadow: the shadow is outside the bounds. A corner radius alone
		// still clips (an Image must round its content), a shadow turns that off. Glass rounds by
		// corner configuration instead: a layer clip would scissor its rim lensing
		bool glass = EffectiveBackground is Material { Kind: MaterialKind.Glass } && OperatingSystem.IsIOSVersionAtLeast(26);

		native.ClipsToBounds = ClipsToBounds || CornerRadius > 0 && Shadow is null && !glass || ClipsByDefault;

		ApplyShadow();
		SyncCornerGeometry();

		ApplyTransform();
	}

	partial void ApplyTransformCore()
	{
		if (native is null)
			return;

		if (!HasTransform)
		{
			native.Transform = CGAffineTransform.MakeIdentity();
			return;
		}

		// linear part: scale then rotate (no translation yet)
		CGAffineTransform transform = CGAffineTransform.MakeScale((nfloat)Scale, (nfloat)Scale);
		transform = CGAffineTransform.Multiply(transform, CGAffineTransform.MakeRotation((nfloat)(Rotation * Math.PI / 180)));

		// UIKit applies the transform about the center; to pivot at AnchorPoint instead, add the
		// translation (I - L)·(P - C) that a change of pivot introduces, then the caller's own translation.
		// Baked into the matrix rather than set on layer.AnchorPoint, which UIView's frame system resets.
		nfloat px = (nfloat)((AnchorPoint.X - 0.5) * native.Bounds.Width);
		nfloat py = (nfloat)((AnchorPoint.Y - 0.5) * native.Bounds.Height);

		transform.Tx = px - (transform.A * px + transform.C * py) + (nfloat)Translation.X;
		transform.Ty = py - (transform.B * px + transform.D * py) + (nfloat)Translation.Y;

		native.Transform = transform;
	}

	partial void FocusCore() =>
		native?.BecomeFirstResponder();

	partial void UnfocusCore() =>
		native?.ResignFirstResponder();


	private protected abstract UIView CreateNative();

	private protected virtual void ApplyProperties()
	{ }

	private protected virtual void OnRealized()
	{ }

	private protected virtual void OnUnrealized()
	{ }

	private protected virtual void UnrealizeChildren()
	{ }

	private protected virtual void ChildHostChanged()
	{ }


	internal UIPointerStyle? PointerStyle()
	{
		if (native is null || PointerEffect is PointerEffect.None)
			return null;

		// only the automatic effect is bound in Microsoft.iOS 26.0 (see PointerEffect)
		return UIPointerStyle.Create(UIPointerEffect.Create(new(native)), null);
	}

	internal UIContextMenuConfiguration? MenuConfiguration()
	{
		if (ContextMenu.Count == 0)
			return null;

		return UIContextMenuConfiguration.Create(
			null,
			null,
			_ =>
			{
				contextMenuActions = ContextMenu.ToNative();

				return UIMenu.Create(contextMenuActions);
			});
	}


	/// <summary>
	/// Builds the native view (if needed) and realizes children and bindings.
	/// </summary>
	/// <returns>The realized native view.</returns>
	public UIView Realize() =>
		Native;

	/// <summary>
	/// Tears down the native view and children deterministically (no finalizers).
	/// </summary>
	public void Unrealize()
	{
		if (native is null)
		{
			DetachBindings();
			UnrealizeChildren();
			return;
		}

		OnUnrealized();
		DetachBindings();

		DropGradient();
		DropMaterial();
		DropInteractions();

		native.RemoveFromSuperview();
		if (OwnsNative)
			native.Dispose();
		native = null;
		defaultTraits = null;
	}

	/// <summary>
	/// Runs any pending layout right now. Call it inside an <see cref="Animator"/>'s changes to animate a layout property.
	/// </summary>
	/// <remarks>Layout properties such as Width or Margin reach the native frame on the next layout pass, after an animation block closes. Calling this method inside the animation keeps them from snapping; <see cref="Animate(Animation, Action, Action{bool}, bool)"/> does this automatically unless layout is disabled.</remarks>
	public static void LayoutNow() =>
		KeyWindow.Current?.LayoutIfNeeded();

	/// <summary>
	/// Adds a native gesture recognizer without forcing the view to realize.
	/// </summary>
	/// <remarks>
	/// This is an escape hatch for gestures the library does not wrap. The recognizer is retained and
	/// attached whenever the view's native peer is realized. The caller owns any separate target or
	/// delegate objects used by the recognizer.
	/// </remarks>
	/// <param name="gesture">The native gesture recognizer to retain and attach.</param>
	public void AddNativeGesture(
		UIGestureRecognizer gesture)
	{
		gestures.Add(gesture);

		native?.AddGestureRecognizer(gesture);
	}

	/// <summary>
	/// Animates the property changes made inside <paramref name="changes"/>.
	/// </summary>
	/// <param name="seconds">The animation duration, in seconds.</param>
	/// <param name="changes">The property changes to animate.</param>
	/// <param name="layout">Whether to run pending layout inside the animation. Disable this for visual-only changes such as colors or opacity.</param>
	public static void Animate(
		double seconds,
		Action changes,
		bool layout = true) =>
		Animate(Animation.Ease(seconds), changes, layout: layout);

	/// <summary>
	/// Animates the property changes made inside <paramref name="changes"/>, following <paramref name="animation"/>.
	/// </summary>
	/// <remarks>For an animation the user can grab mid-flight, create an <see cref="Animator"/> instead.</remarks>
	/// <param name="animation">The timing and easing to use.</param>
	/// <param name="changes">The property changes to animate.</param>
	/// <param name="completed">Called when the animation completes, with whether it finished normally.</param>
	/// <param name="layout">Whether to run pending layout inside the animation. Disable this for visual-only changes such as colors or opacity.</param>
	public static void Animate(
		Animation animation,
		Action changes,
		Action<bool>? completed = null,
		bool layout = true)
	{
		UICompletionHandler done = finished => completed?.Invoke(finished);

		Action animated = () =>
		{
			changes();

			if (layout)
				LayoutNow();
		};

		if (animation.SpringDamping is double damping)
		{
			UIView.AnimateNotify(
				animation.Duration,
				animation.Delay,
				(nfloat)damping,
				0,
				UIViewAnimationOptions.AllowUserInteraction,
				animated,
				done);
		}
		else
		{
			UIView.AnimateNotify(
				animation.Duration,
				animation.Delay,
				Options(animation.Easing),
				animated,
				done);
		}
	}

	/// <summary>
	/// Transitions this view from its current look to the one produced by <paramref name="changes"/>, using <paramref name="style"/>.
	/// </summary>
	/// <remarks>Use it for changes that can't be animated as properties, such as swapping an image or symbol.</remarks>
	/// <param name="style">How the old look gives way to the new one.</param>
	/// <param name="seconds">The transition duration, in seconds.</param>
	/// <param name="changes">The changes to transition to.</param>
	/// <param name="completed">Called when the transition completes, with whether it finished normally.</param>
	public void Transition(
		TransitionStyle style,
		double seconds,
		Action changes,
		Action<bool>? completed = null) =>
		Transition(style, Animation.Ease(seconds), changes, completed);

	/// <summary>
	/// Transitions this view from its current look to the one produced by <paramref name="changes"/>, using <paramref name="style"/> and following <paramref name="animation"/>.
	/// </summary>
	/// <remarks>Uses the animation's duration, easing and delay; a spring runs eased in and out for its duration. When the view isn't realized, <paramref name="changes"/> runs right away without a transition.</remarks>
	/// <param name="style">How the old look gives way to the new one.</param>
	/// <param name="animation">The timing and easing to use.</param>
	/// <param name="changes">The changes to transition to.</param>
	/// <param name="completed">Called when the transition completes, with whether it finished normally.</param>
	public void Transition(
		TransitionStyle style,
		Animation animation,
		Action changes,
		Action<bool>? completed = null)
	{
		UIViewAnimationOptions options = Options(style) | Options(animation.SpringDamping is null ? animation.Easing : Easing.EaseInOut);

		void Run()
		{
			if (native is null)
			{
				changes();
				completed?.Invoke(true);
				return;
			}

			UIView.TransitionNotify(native, animation.Duration, options, changes, finished => completed?.Invoke(finished));
		}

		if (animation.Delay > 0)
		{
			DispatchQueue.MainQueue.DispatchAfter(
				new(DispatchTime.Now, TimeSpan.FromSeconds(animation.Delay)),
				Run);
		}
		else
			Run();
	}

}

/// <summary>
/// Observes touch-down state without competing with the view's actual tap, drag or other gestures.
/// Another recognizer may still prevent it, which restores the pressed state when scrolling begins.
/// </summary>
sealed class PassivePressGestureRecognizer(
	Action action) : UILongPressGestureRecognizer(action)
{
	public override bool CanPreventGestureRecognizer(
		UIGestureRecognizer preventedGestureRecognizer) =>
		false;
}

internal sealed class ContextMenuDelegate : NSObject, IUIContextMenuInteractionDelegate
{
	readonly View? element;

	public ContextMenuDelegate(
		View element)
	{
		this.element = element;
	}

	public ContextMenuDelegate(
		NativeHandle handle) : base(handle)
	{ }


	public UIContextMenuConfiguration? GetConfigurationForMenu(
		UIContextMenuInteraction interaction,
		CGPoint location) =>
		element?.MenuConfiguration();

	public UITargetedPreview? GetPreviewForHighlightingMenu(
		UIContextMenuInteraction interaction,
		UIContextMenuConfiguration configuration) =>
		interaction.View is { Window: not null } view && ResizableParameters(view) is { } parameters
			? new(view, parameters)
			: null;

	// A menu action may have moved the view, and by default it flies back to where it was lifted from. UIKit animates
	// it to the new place itself and reads that from the screen, so the view's own animation has to be gone by then.
	public UITargetedPreview? GetPreviewForDismissingMenu(
		UIContextMenuInteraction interaction,
		UIContextMenuConfiguration configuration)
	{
		if (interaction.View is not { Window: not null, Superview: { } parent } view)
			return null;

		if (ResizableParameters(view) is { } parameters)
		{
			// only the move is UIKit's here, the view keeps animating its own size
			foreach (string key in view.Layer.AnimationKeys ?? [])
				if (key.StartsWith("position"))
					view.Layer.RemoveAnimation(key);

			return new(view, parameters, new UIPreviewTarget(parent, view.Center));
		}

		view.Layer.RemoveAllAnimations();
		CATransaction.Flush();

		return new(view);
	}


	// before iOS 26 the lifted view is clipped to the size it was lifted with, so one that grows needs room beside it.
	// a view without a background keeps the default, UIKit puts a plate behind it.
	static UIPreviewParameters? ResizableParameters(
		UIView view)
	{
		const float room = 16;

		if (OperatingSystem.IsIOSVersionAtLeast(26) || view.BackgroundColor is not { } background || background.CGColor.Alpha == 0)
			return null;

		return new()
		{
			BackgroundColor = UIColor.Clear,
			VisiblePath = UIBezierPath.FromRect(view.Bounds.Inset(-room, 0)),
			// measured from the visible path, not from the view
			ShadowPath = UIBezierPath.FromRoundedRect(new CGRect(new CGPoint(room, 0), view.Bounds.Size), view.Layer.CornerRadius)
		};
	}
}

internal sealed class PointerInteractionDelegate : UIPointerInteractionDelegate
{
	readonly View? element;

	public PointerInteractionDelegate(
		View element)
	{
		this.element = element;
	}

	public PointerInteractionDelegate(
		NativeHandle handle) : base(handle)
	{ }


	public override UIPointerStyle? GetStyleForRegion(
		UIPointerInteraction interaction,
		UIPointerRegion region) =>
		element?.PointerStyle();
}
