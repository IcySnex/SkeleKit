namespace SkeleKit;

/// <summary>
/// A multi-line text input.
/// </summary>
public class TextEditor : Control
{
	(UIToolbar Bar, UIBarButtonItem[] Items)? accessoryBar;
	AccessoryHost? accessoryHost;


	UITextView Ui => (UITextView)Native;


	/// <summary>
	/// The current text.
	/// </summary>
	public Bindable<string> Text
	{
		get => text;
		set => textBinding = Register(textBinding, value, value => Set(ref text, value ?? string.Empty, ApplyText));
	}
	string text = string.Empty;
	Binding<string>? textBinding;

	/// <summary>
	/// The most characters the user can enter, or null for no limit.
	/// </summary>
	/// <remarks>
	/// Counts characters as the user sees them, so an emoji is one. Typing stops at the limit and
	/// pasted text is cut to fit; text a keyboard is still composing is checked once committed.
	/// Text set in code is not shortened.
	/// </remarks>
	public int? MaxLength
	{
		get => maxLength;
		set
		{
			TextLimit.Validate(value);
			maxLength = value;
		}
	}
	int? maxLength;

	/// <summary>
	/// What the editor holds, so the system can offer autofill.
	/// </summary>
	public ContentKind ContentKind
	{
		get => contentKind;
		set => Set(ref contentKind, value, ApplyTraits, affectsMeasure: false);
	}
	ContentKind contentKind;

	/// <summary>
	/// When typing is automatically capitalized.
	/// </summary>
	public Capitalization Capitalization
	{
		get => capitalization;
		set => Set(ref capitalization, value, ApplyTraits, affectsMeasure: false);
	}
	Capitalization capitalization = Capitalization.Sentences;

	/// <summary>
	/// Whether the keyboard autocorrects and spell-checks the input.
	/// </summary>
	public bool Autocorrection
	{
		get => autocorrection;
		set => Set(ref autocorrection, value, ApplyTraits, affectsMeasure: false);
	}
	bool autocorrection = true;

	/// <summary>
	/// Whether iOS checks grammar while typing, or null to follow the system default.
	/// </summary>
	/// <remarks>
	/// iOS 27 and later.
	/// </remarks>
	public bool? GrammarChecking
	{
		get => grammarChecking;
		set => Set(ref grammarChecking, value, ApplyTraits, affectsMeasure: false);
	}
	bool? grammarChecking;

	/// <summary>
	/// The color scheme of the raised keyboard.
	/// </summary>
	public KeyboardLook KeyboardLook
	{
		get => keyboardLook;
		set => Set(ref keyboardLook, value, ApplyTraits, affectsMeasure: false);
	}
	KeyboardLook keyboardLook = KeyboardLook.Default;

	/// <summary>
	/// A bar above the raised keyboard with Done and optional previous/next arrows.
	/// </summary>
	public KeyboardToolbar KeyboardToolbar
	{
		get => keyboardToolbar;
		set => Set(ref keyboardToolbar, value, ApplyToolbar, affectsMeasure: false);
	}
	KeyboardToolbar keyboardToolbar;

	/// <summary>
	/// A custom view above the raised keyboard.
	/// </summary>
	/// <remarks>
	/// Wins over <see cref="KeyboardToolbar"/>; one view per field.
	/// </remarks>
	public View? KeyboardAccessory
	{
		get => keyboardAccessory;
		set => Set(ref keyboardAccessory, value, ApplyToolbar, affectsMeasure: false);
	}
	View? keyboardAccessory;

	/// <summary>
	/// Base font size in points, scaled by Dynamic Type.
	/// </summary>
	public Bindable<double> FontSize
	{
		get => fontSize;
		set => fontSizeBinding = Register(fontSizeBinding, value, value => Set(ref fontSize, value, ApplyFont));
	}
	double fontSize = 17;
	Binding<double>? fontSizeBinding;

	/// <summary>
	/// The smallest point size Dynamic Type may produce, or NaN for no lower bound.
	/// </summary>
	public double MinFontSize
	{
		get => minFontSize;
		set => Set(ref minFontSize, value, ApplyFont);
	}
	double minFontSize = double.NaN;

	/// <summary>
	/// The largest point size Dynamic Type may produce, or NaN for no upper bound.
	/// </summary>
	/// <remarks>
	/// Set this and <see cref="MinFontSize"/> to the same value for fixed-size text.
	/// </remarks>
	public double MaxFontSize
	{
		get => maxFontSize;
		set => Set(ref maxFontSize, value, ApplyFont);
	}
	double maxFontSize = double.NaN;

	/// <summary>
	/// The weight the text is drawn at.
	/// </summary>
	public Bindable<FontWeight> FontWeight
	{
		get => fontWeight;
		set => fontWeightBinding = Register(fontWeightBinding, value, value => Set(ref fontWeight, value, ApplyFont));
	}
	FontWeight fontWeight = SkeleKit.FontWeight.Regular;
	Binding<FontWeight>? fontWeightBinding;

	/// <summary>
	/// The system font design the text uses.
	/// </summary>
	public FontDesign FontDesign
	{
		get => fontDesign;
		set => Set(ref fontDesign, value, ApplyFont);
	}
	FontDesign fontDesign;

	/// <summary>
	/// Invoked with the new value whenever the text changes.
	/// </summary>
	public Action<string>? TextChanged { get; set; }


	void ApplyText() =>
		Ui.Text = text;

	void ApplyFont() =>
		Ui.Font = Fonts.Scaled(fontSize, fontWeight, fontDesign, minFontSize, maxFontSize);

	void ApplyToolbar()
	{
		accessoryHost = keyboardAccessory is View custom
			? AccessoryHost.ForKeyboard(custom, Ui)
			: null;
		accessoryBar = keyboardAccessory is null && keyboardToolbar is not KeyboardToolbar.None
			? Keyboards.Toolbar(this, keyboardToolbar)
			: null;

		Ui.InputAccessoryView = accessoryHost as UIView ?? accessoryBar?.Bar;
		ReloadKeyboard();
	}

	void ApplyTraits()
	{
		TextField.ApplyContentType(Ui.TextContentType, contentKind, type => Ui.TextContentType = type);

		Ui.AutocapitalizationType = capitalization switch
		{
			Capitalization.None => UITextAutocapitalizationType.None,
			Capitalization.Words => UITextAutocapitalizationType.Words,
			Capitalization.Characters => UITextAutocapitalizationType.AllCharacters,
			_ => UITextAutocapitalizationType.Sentences
		};
		Ui.AutocorrectionType = autocorrection ? UITextAutocorrectionType.Yes : UITextAutocorrectionType.No;
		Ui.SpellCheckingType = autocorrection ? UITextSpellCheckingType.Yes : UITextSpellCheckingType.No;
		if (OperatingSystem.IsIOSVersionAtLeast(27))
		{
			Ui.GrammarCheckingType = grammarChecking switch
			{
				true => UITextGrammarCheckingType.Yes,
				false => UITextGrammarCheckingType.No,
				_ => UITextGrammarCheckingType.Default
			};
		}
		Ui.KeyboardAppearance = Keyboards.Appearance(keyboardLook);
		ReloadKeyboard();
	}

	void ReloadKeyboard()
	{
		if (Ui.IsFirstResponder)
			Ui.ReloadInputViews();
	}

	void OnChanged()
	{
		// a composing keyboard commits past the limit without asking first
		if (maxLength is int maximum && Ui.MarkedTextRange is null && Ui.Text is string typed && TextLimit.Length(typed) > maximum)
			Ui.Text = TextLimit.Clamp(typed, maximum);

		string value = Ui.Text ?? string.Empty;

		Set(ref text, value);
		TextChanged?.Invoke(value);

		if (textBinding?.Trigger is UpdateTrigger.PropertyChanged)
			textBinding.PushToSource(value);
	}

	void OnEditingEnded()
	{
		if (textBinding?.Trigger is UpdateTrigger.FocusLost)
			textBinding.PushToSource(Ui.Text ?? string.Empty);
	}


	private protected override UIView CreateNative()
	{
		UITextView view = new()
		{
			Editable = true,
			AdjustsFontForContentSizeCategory = true
		};
		view.ObserveContentSize(this, static owner =>
		{
			owner.ApplyFont();
			owner.InvalidateMeasure();
		});

		view.Changed += (_, _) => OnChanged();
		view.ShouldChangeText = (textView, range, replacement) =>
		{
			if (maxLength is not int maximum || textView.MarkedTextRange is not null)
				return true;

			if (TextLimit.Fit(textView.Text ?? string.Empty, range, replacement, maximum) is not { } fit)
				return true;

			if (fit.Caret >= 0)
			{
				textView.Text = fit.Text;
				textView.SelectedRange = new NSRange(fit.Caret, 0);

				OnChanged();
			}

			return false;
		};
		view.Ended += (_, _) => OnEditingEnded();

		return view;
	}

	private protected override void ApplyProperties()
	{
		ApplyText();
		ApplyFont();
		ApplyTraits();
		ApplyToolbar();
	}


	/// <inheritdoc/>
	protected override Size MeasureOverride(
		Size availableSize)
	{
		UITextView view = Ui;

		CGSize fit = view.SizeThatFits(ClampToFinite(availableSize));

		UIFont font = view.Font ?? Fonts.Scaled(fontSize, SkeleKit.FontWeight.Regular, FontDesign.Default, minFontSize, maxFontSize);
		UIEdgeInsets inset = view.TextContainerInset;
		nfloat lineFloor = (nfloat)Math.Ceiling(font.LineHeight) + inset.Top + inset.Bottom;

		nfloat resultHeight = string.IsNullOrEmpty(view.Text)
			? lineFloor
			: (nfloat)Math.Max(fit.Height, lineFloor);

		return new(fit.Width, resultHeight);
	}
}
