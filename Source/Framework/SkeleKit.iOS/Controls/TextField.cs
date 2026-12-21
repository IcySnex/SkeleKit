using System.Windows.Input;
using ObjCRuntime;

namespace SkeleKit;

/// <summary>
/// A single-line text input.
/// </summary>
public class TextField : Control
{
	private protected class SkeleTextField : UITextField
	{
		const int EdgePadding = 8;
		const int TextGapLeft = 0;
		const int TextGapRight = 8;


		public SkeleTextField()
		{ }

		public SkeleTextField(
			NativeHandle handle) : base(handle)
		{ }


		CGRect Inset(
			CGRect rect)
		{
			if (LeftView is not null)
			{
				rect.X += TextGapLeft;
				rect.Width -= TextGapLeft;
			}

			if (RightView is not null)
				rect.Width -= TextGapRight;

			return rect;
		}


		public override CGRect LeftViewRect(
			CGRect forBounds)
		{
			if (LeftView is not UIView view)
				return base.LeftViewRect(forBounds);

			CGSize size = view.Frame.Size;
			return new(EdgePadding, (forBounds.Height - size.Height) / 2, size.Width, size.Height);
		}

		public override CGRect RightViewRect(
			CGRect forBounds)
		{
			if (RightView is not UIView view)
				return base.RightViewRect(forBounds);

			CGSize size = view.Frame.Size;
			return new(forBounds.Width - size.Width - EdgePadding, (forBounds.Height - size.Height) / 2, size.Width, size.Height);
		}

		public override CGRect TextRect(
			CGRect forBounds) =>
			Inset(base.TextRect(forBounds));

		public override CGRect EditingRect(
			CGRect forBounds) =>
			Inset(base.EditingRect(forBounds));
	}


	(UIToolbar Bar, UIBarButtonItem[] Items)? accessoryBar;
	AccessoryHost? accessoryHost;
	UIImageView? leadingView;
	UIImageView? trailingView;


	private protected UITextField Ui => (UITextField)Native;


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
	bool suppressNativeTextChange;

	/// <summary>
	/// Placeholder text shown when empty.
	/// </summary>
	public Bindable<string?> Placeholder
	{
		get => placeholder;
		set => placeholderBinding = Register(placeholderBinding, value, value => Set(ref placeholder, value, ApplyPlaceholder));
	}
	string? placeholder;
	Binding<string?>? placeholderBinding;

	/// <summary>
	/// The local icon shown before the text, or null for none.
	/// </summary>
	public Bindable<ImageSource?> LeadingIcon
	{
		get => leadingIcon;
		set => leadingIconBinding = Register(leadingIconBinding, value, value => Set(ref leadingIcon, value, ApplyLeading));
	}
	ImageSource? leadingIcon;
	Binding<ImageSource?>? leadingIconBinding;

	/// <summary>
	/// The local icon shown after the text, or null for none.
	/// </summary>
	/// <remarks>
	/// Shares the trailing slot with <see cref="ClearButton"/>, so an icon hides the clear button.
	/// </remarks>
	public Bindable<ImageSource?> TrailingIcon
	{
		get => trailingIcon;
		set => trailingIconBinding = Register(trailingIconBinding, value, value => Set(ref trailingIcon, value, ApplyTrailing));
	}
	ImageSource? trailingIcon;
	Binding<ImageSource?>? trailingIconBinding;

	/// <summary>
	/// How the field draws its frame.
	/// </summary>
	public TextFieldStyle Kind
	{
		get => kind;
		set => Set(ref kind, value, ApplyStyle);
	}
	TextFieldStyle kind = TextFieldStyle.Rounded;

	/// <summary>
	/// Which on-screen keyboard to show while editing.
	/// </summary>
	public KeyboardType Keyboard
	{
		get => keyboard;
		set => Set(ref keyboard, value, ApplyKeyboard, affectsMeasure: false);
	}
	KeyboardType keyboard = KeyboardType.Default;

	/// <summary>
	/// The label shown on the keyboard's return key.
	/// </summary>
	public ReturnKeyType ReturnKey
	{
		get => returnKey;
		set => Set(ref returnKey, value, ApplyReturnKey, affectsMeasure: false);
	}
	ReturnKeyType returnKey = ReturnKeyType.Default;

	/// <summary>
	/// What the field holds, so the system can offer autofill (passwords, one-time codes, contacts).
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
	/// When the field shows its built-in clear button.
	/// </summary>
	/// <remarks>
	/// Clearing preserves focus and updates <see cref="Text"/> and <see cref="TextChanged"/>.
	/// </remarks>
	public ClearButton ClearButton
	{
		get => clearButton;
		set => Set(ref clearButton, value, ApplyTraits);
	}
	ClearButton clearButton;

	/// <summary>
	/// Whether the return key is disabled while the field is empty.
	/// </summary>
	public bool RequiresText
	{
		get => requiresText;
		set => Set(ref requiresText, value, ApplyTraits, affectsMeasure: false);
	}
	bool requiresText;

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

	/// <summary>
	/// Command invoked when the user taps the keyboard's return key.
	/// </summary>
	public ICommand? SubmitCommand { get; set; }

	/// <summary>
	/// The parameter passed to <see cref="SubmitCommand"/>.
	/// </summary>
	public object? SubmitCommandParameter { get; set; }


	void ApplyText() =>
		Ui.Text = text;

	void ApplyPlaceholder() =>
		Ui.Placeholder = placeholder;

	void ApplyLeading()
	{
		leadingView = leadingIcon is ImageSource source && ResolveIcon(source) is UIImage image ? IconView(image) : null;

		Ui.LeftView = leadingView;
		Ui.LeftViewMode = leadingView is null ? UITextFieldViewMode.Never : UITextFieldViewMode.Always;
	}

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

	void ApplyStyle() =>
		Ui.BorderStyle = kind switch
		{
			TextFieldStyle.Plain => UITextBorderStyle.None,
			TextFieldStyle.Line => UITextBorderStyle.Line,
			TextFieldStyle.Bezel => UITextBorderStyle.Bezel,
			_ => UITextBorderStyle.RoundedRect
		};

	void ApplyTraits()
	{
		ApplyContentType(Ui.TextContentType, contentKind, type => Ui.TextContentType = type);

		Ui.ClearButtonMode = clearButton switch
		{
			ClearButton.WhileEditing => UITextFieldViewMode.WhileEditing,
			ClearButton.UnlessEditing => UITextFieldViewMode.UnlessEditing,
			ClearButton.Always => UITextFieldViewMode.Always,
			_ => UITextFieldViewMode.Never
		};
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
		Ui.EnablesReturnKeyAutomatically = requiresText;
		Ui.KeyboardAppearance = Keyboards.Appearance(keyboardLook);
		ReloadKeyboard();
	}

	void ApplyKeyboard()
	{
		Ui.KeyboardType = keyboard switch
		{
			KeyboardType.Numeric => UIKeyboardType.NumberPad,
			KeyboardType.Decimal => UIKeyboardType.DecimalPad,
			KeyboardType.Phone => UIKeyboardType.PhonePad,
			KeyboardType.Email => UIKeyboardType.EmailAddress,
			KeyboardType.Url => UIKeyboardType.Url,
			_ => UIKeyboardType.Default
		};
		ReloadKeyboard();
	}

	void ApplyReturnKey()
	{
		Ui.ReturnKeyType = returnKey switch
		{
			ReturnKeyType.Go => UIReturnKeyType.Go,
			ReturnKeyType.Next => UIReturnKeyType.Next,
			ReturnKeyType.Search => UIReturnKeyType.Search,
			ReturnKeyType.Send => UIReturnKeyType.Send,
			ReturnKeyType.Done => UIReturnKeyType.Done,
			_ => UIReturnKeyType.Default
		};
		ReloadKeyboard();
	}

	void ReloadKeyboard()
	{
		if (Ui.IsFirstResponder)
			Ui.ReloadInputViews();
	}

	void OnEdited()
	{
		if (suppressNativeTextChange)
			return;

		// a composing keyboard commits past the limit without asking first
		if (maxLength is int maximum && Ui.MarkedTextRange is null && Ui.Text is string typed && TextLimit.Length(typed) > maximum)
			Ui.Text = TextLimit.Clamp(typed, maximum);

		string value = Ui.Text ?? string.Empty;

		Set(ref text, value);
		TextChanged?.Invoke(value);

		if (textBinding?.Trigger is UpdateTrigger.PropertyChanged)
			textBinding.PushToSource(value);
	}

	
	private protected void RunNativeTextUpdate(
		Action update)
	{
		suppressNativeTextChange = true;

		try
		{
			update();
		}
		finally
		{
			suppressNativeTextChange = false;
		}
	}

	void OnEditingEnded()
	{
		if (suppressNativeTextChange)
			return;

		if (textBinding?.Trigger is UpdateTrigger.FocusLost)
			textBinding.PushToSource(Ui.Text ?? string.Empty);
	}

	private protected override UIView CreateNative()
	{
		UITextField field = new SkeleTextField
		{
			BorderStyle = UITextBorderStyle.RoundedRect,
			AdjustsFontForContentSizeCategory = true
		};
		field.ObserveContentSize(this, static owner =>
		{
			owner.ApplyFont();
			owner.InvalidateMeasure();
		});

		field.EditingChanged += (_, _) => OnEdited();
		field.EditingDidEnd += (_, _) => OnEditingEnded();

		field.ShouldChangeCharacters = (textField, range, replacement) =>
		{
			if (maxLength is not int maximum || textField.MarkedTextRange is not null)
				return true;

			if (TextLimit.Fit(textField.Text ?? string.Empty, range, replacement, maximum) is not { } fit)
				return true;

			if (fit.Caret >= 0)
			{
				textField.Text = fit.Text;
				if (textField.GetPosition(textField.BeginningOfDocument, fit.Caret) is UITextPosition position)
					textField.SelectedTextRange = textField.GetTextRange(position, position);

				OnEdited();
			}

			return false;
		};

		field.ShouldClear = textField =>
		{
			textField.Text = "";
			OnEdited();
			return false;
		};

		field.ShouldReturn = textField =>
		{
			textField.ResignFirstResponder();
			object? parameter = SubmitCommandParameter;

			if (SubmitCommand is ICommand submit && submit.CanExecute(parameter))
				submit.Execute(parameter);

			return true;
		};

		return field;
	}

	private protected override void ApplyProperties()
	{
		ApplyText();
		ApplyPlaceholder();
		ApplyStyle();
		ApplyLeading();
		ApplyTrailing();
		ApplyFont();
		ApplyKeyboard();
		ApplyReturnKey();
		ApplyTraits();
		ApplyToolbar();
	}

	private protected virtual void ApplyTrailing()
	{
		trailingView = trailingIcon is ImageSource source && ResolveIcon(source) is UIImage image ? IconView(image) : null;

		Ui.RightView = trailingView;
		Ui.RightViewMode = trailingView is null ? UITextFieldViewMode.Never : UITextFieldViewMode.Always;
	}


	private protected static UIImage? ResolveIcon(
		ImageSource source) =>
		source.ResolveLocal(defaultSymbolSize: 15);

	static UIImageView IconView(
		UIImage image) =>
		new(image)
		{
			ContentMode = UIViewContentMode.Center,
			TintColor = UIColor.SecondaryLabel,
			Frame = new(0, 0, image.Size.Width, image.Size.Height)
		};


	internal static void ApplyContentType(
		NSString? current,
		ContentKind kind,
		Action<NSString> assign)
	{
		NSString? type = kind switch
		{
			ContentKind.Username => UITextContentType.Username,
			ContentKind.Password => UITextContentType.Password,
			ContentKind.NewPassword => UITextContentType.NewPassword,
			ContentKind.OneTimeCode => UITextContentType.OneTimeCode,
			ContentKind.Email => UITextContentType.EmailAddress,
			ContentKind.Name => UITextContentType.Name,
			ContentKind.PhoneNumber => UITextContentType.TelephoneNumber,
			ContentKind.StreetAddress => UITextContentType.FullStreetAddress,
			ContentKind.Url => UITextContentType.Url,
			_ => null
		};

		if (type is not null)
			assign(type);
		else if (current is not null)
			assign(new(""));
	}
}
