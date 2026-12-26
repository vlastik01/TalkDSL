namespace St2Native.Core.Migration.Maui;

/// <summary>
/// Remigrate contracts for MAUI CommunityToolkit behaviors already fixed in Live.
/// CI asserts that a fresh <see cref="MauiMigrator.Migrate"/> of a minimal XAML fixture
/// produces the required Shared markers / non-hollow match branches.
/// </summary>
public sealed record MauiBehaviorRemigrateContract(
    string Subject,
    IReadOnlyList<string> RequiredSubstrings,
    IReadOnlyList<string> RequiredNonHollowSymbols);

/// <summary>
/// Source of truth for batch-1 deterministic remigrate expectations.
/// Prefer hoister/emitter/catalog C# over agent rules — agents only author new mappings.
/// </summary>
public static class MauiBehaviorRemigrateContracts
{
    /// <summary>
    /// Behaviors with Live parity that must survive remigrate without Shared copy-paste.
    /// </summary>
    public static IReadOnlyList<MauiBehaviorRemigrateContract> Batch1 { get; } =
    [
        new(
            "SelectAllOnFocusBehavior",
            ["selectAllOnFocus: true"],
            []),
        new(
            "FocusBorderEffect",
            ["focusBorderColor:", "TextField new"],
            []),
        new(
            "CalculatorGridDisplay",
            ["Overlay new", "Grid new", "rowHeights:", "fontFamily:"],
            []),
        new(
            "SetFocusOnEntryCompletedBehavior",
            ["focusKey:", "nextFocusKey:"],
            []),
        new(
            "IconTintColorBehavior",
            ["tintColor:", "equalChildren: true"],
            []),
        new(
            "EmailValidationBehavior",
            [],
            ["behavior_EmailValidationBehavior"]),
        new(
            "UriValidationBehavior",
            ["isValidUriKind:"],
            ["behavior_UriValidationBehavior"]),
        new(
            "UserStoppedTypingBehavior",
            ["Cmd cancel:", "stoppedTyping", "withCmd:"],
            ["behavior_UserStoppedTypingBehavior"]),
        new(
            "MaskedBehavior",
            [],
            ["behavior_MaskedBehavior"]),
        new(
            "NumericValidationBehavior",
            [],
            ["behavior_NumericValidationBehavior"]),
        new(
            "MultiValidationBehavior",
            [],
            ["behavior_MultiValidationBehavior"]),
        new(
            "RequiredStringValidationBehavior",
            [],
            ["behavior_RequiredStringValidationBehavior"]),
        new(
            "TextValidationBehavior",
            [],
            ["behavior_TextValidationBehavior"]),
        new(
            "StatusBarBehavior",
            ["Slider new", "Stepper new", "value:", "increment:"],
            ["behavior_StatusBarBehavior"]),
        new(
            "Slider",
            ["Slider new", "min:", "max:", "value:", "foregroundColor: #blue"],
            []),
        new(
            "SliderValueLabel",
            [
                "#value -> 0",
                "#setValue -> [",
                "value: (model at: #value)",
                "sliderKey: #value",
                "onChange: [ :val | dispatch value: #{ #type -> #setValue. #value -> val } ]",
                "asFixed1",
                "Slider value is"
            ],
            ["setValue"]),
        new(
            "Stepper",
            ["Stepper new", "increment:", "value:"],
            []),
        new(
            "StepperValueLabel",
            [
                "#value -> 0",
                "#setValue -> [",
                "value: (model at: #value)",
                "increment: 0.1",
                "onChange: [ :val | dispatch value: #{ #type -> #setValue. #value -> val } ]",
                "asFixed1",
                "Stepper value is"
            ],
            ["setValue"]),
        new(
            "SwitchIsToggledLabel",
            [
                "#isToggled -> false",
                "#setIsToggled -> [",
                "isOn: (model at: #isToggled)",
                "onChange: [ :val | dispatch value: #{ #type -> #setIsToggled. #value -> val } ]",
                "Switch is now True",
                "Switch is now False"
            ],
            ["setIsToggled"]),
        new(
            "CheckBoxIsCheckedLabel",
            [
                "#isChecked -> false",
                "#setIsChecked -> [",
                "CheckBox new",
                "isChecked: (model at: #isChecked)",
                "onChange: [ :val | dispatch value: #{ #type -> #setIsChecked. #value -> val } ]",
                "CheckBox is now True",
                "CheckBox is now False"
            ],
            ["setIsChecked"]),
        new(
            "DatePickerUnboundFormat",
            [
                "#selectedDate -> '' todayDateString",
                "#setSelectedDate -> [",
                "DatePicker new",
                "value: (model at: #selectedDate) asString",
                "format: 'D'",
                "onChange: [ :val | dispatch value: #{ #type -> #setSelectedDate. #value -> val } ]"
            ],
            ["setSelectedDate"]),
        new(
            "TimePickerUnboundFormat",
            [
                "#selectedTime -> '12:00:00 AM'",
                "#setSelectedTime -> [",
                "TimePicker new",
                "value: (model at: #selectedTime) asString",
                "format: 'T'",
                "onChange: [ :val | dispatch value: #{ #type -> #setSelectedTime. #value -> val } ]"
            ],
            ["setSelectedTime"]),
        new(
            "ActivityIndicatorRunningSwitch",
            [
                "#isRunning -> true",
                "#setIsRunning -> [",
                "Spinner new",
                "isRunning: (model at: #isRunning)",
                "isOn: (model at: #isRunning)",
                "onChange: [ :val | dispatch value: #{ #type -> #setIsRunning. #value -> val } ]"
            ],
            ["setIsRunning"]),
        new(
            "ProgressBar",
            ["ProgressBar new", "progress: (model at: #progress)", "height: 8"],
            []),
        new(
            "ProgressBarTimerDemo",
            [
                "#progress -> 0",
                "#progressTick -> [",
                "progress: (model at: #progress)",
                "asPercent0",
                "complete",
                "Sub key: #progressBar every: 100 dispatch: #progressTick"
            ],
            ["progressTick"]),
        new(
            "CarouselAnimalCards",
            [
                "mauiAnimals",
                "orientation: #horizontal",
                "animalCards:",
                "animalCard:",
                "#selectCarouselItem -> [",
                "(item at: #name)",
                "(item at: #image)"
            ],
            ["selectCarouselItem"]),
        new(
            "CollectionViewGridSpan",
            [
                "mauiAnimals",
                "inGroupsOf: 2",
                "itemPair:",
                "columnWidths: '*,*'",
                "spacing: 12",
                "(item at: #name)",
                "(item at: #image)"
            ],
            []),
        new(
            "IndicatorCarouselDemo",
            [
                "#indicatorIndex -> 0",
                "indicatorDots:",
                "indicatorCarousel:",
                "#selectCarouselItem -> [",
                "#selectIndicator -> [",
                "#swipeToIndicator -> [",
                "Cmd swipe: #indicatorCarousel to:",
                "animationKey: #indicatorCarousel",
                "indexOf:",
                "mauiAnimals",
                "carouselPosition:",
                "carouselDotCount:",
                "onCarouselPosition:",
                "visibleDotCount:",
                "dotForPage:",
                "pageForDot:",
                "pageKey: #indicatorDots"
            ],
            ["selectCarouselItem", "selectIndicator", "swipeToIndicator"]),
        new(
            "RefreshViewDemo",
            [
                "RefreshView new",
                "isRefreshing:",
                "onRefresh:",
                "makeItems:",
                "refreshItemCard:",
                "refreshItemsWrap:",
                "palette",
                "Cmd delay: 2000",
                "#refreshDone",
                "WrapStack new",
                "Pull down to add items",
                // Host chrome: Live/Swift/Kotlin HOST_PARITY RefreshViewPointerPull (no wheel fling).
                "dispatch value: #{ #type -> #refresh }"
            ],
            ["refresh", "refreshDone"]),
        new(
            "SwipeViewDemo",
            [
                "SwipeView new",
                "rightItems:",
                "swipeItemRow:",
                "Delete",
                "#BE123C",
                "#deleteAnimal",
                "putImmutable:"
            ],
            ["deleteAnimal"]),
        new(
            "EllipseDemo",
            [
                "Ellipse new",
                "fill:",
                "stroke:",
                "strokeThickness:",
                "width: 150",
                "height: 50",
                "height: 150"
            ],
            []),
        new(
            "GraphicsViewDemo",
            [
                "GraphicsView new",
                "drawable: #clock",
                "width: 300",
                "height: 300",
                "alignment: #center",
                "verticalAlignment: #center"
            ],
            []),
        new(
            "LineDemo",
            [
                "Line new",
                "x1:",
                "y1:",
                "x2:",
                "y2:",
                "stroke:",
                "strokeThickness:",
                "strokeLineCap:",
                "alignment: #center",
                "verticalAlignment: #center"
            ],
            []),
        new(
            "PolygonDemo",
            [
                "Polygon new",
                "points:",
                "fill:",
                "stroke:",
                "strokeThickness:",
                "alignment: #center",
                "verticalAlignment: #center"
            ],
            []),
        new(
            "PolylineDemo",
            [
                "Polyline new",
                "points:",
                "stroke:",
                "strokeThickness:",
                "strokeLineJoin:",
                "aspect:",
                "alignment: #center",
                "verticalAlignment: #center"
            ],
            []),
        new(
            "FlyoutPageNamedColor",
            [
                "mauiNamedColors",
                "#namedColors",
                "#selectColor -> [",
                "#showFlyoutClicked -> [",
                "flyoutColor",
                "asFixed2",
                "Choose a color",
                "backgroundColor: (model at: #flyoutColor)"
            ],
            ["selectColor", "showFlyoutClicked"]),
        new(
            "NavigationPageDemoPush",
            [
                "#openControl",
                "#route -> #labelDemo",
                "#route -> #imageDemo",
                "#route -> #boxViewDemo",
                "#route -> #webViewDemo",
                "Go to Label demo page"
            ],
            []),
        new(
            "WebViewDemo",
            [
                "WebView new",
                "source:",
                "https://www.microsoft.com"
            ],
            []),
        new(
            "TabbedPageNamedColor",
            [
                "mauiTabbedNamedColors",
                "#tabbedTabs",
                "#selectTab -> [",
                "TabBar new",
                "fillHeight: true",
                "dock: #bottom",
                "selectedColor: '#512BD4'",
                "Cmd animate: #tabbedBody",
                "backgroundColor: (model at: #tabbedColor)"
            ],
            ["selectTab"]),
        new(
            "RadioButton",
            ["RadioButton new", "isChecked:", "group:", "text:"],
            []),
        new(
            "RadioButtonChoiceLabels",
            [
                "#selectColorChoice -> [",
                "#selectFruitChoice -> [",
                "#colorStatus",
                "#fruitStatus",
                "You have chosen:",
                "onChange: [ :on | (on == true) ifTrue: [ dispatch value: #{ #type -> #selectColorChoice. #value -> 'Red' } ] ]",
                "group: 'colors'",
                "group: 'fruits'"
            ],
            ["selectColorChoice", "selectFruitChoice"]),
        new(
            "SearchBarPropertySearch",
            [
                "#searchQuery",
                "#searchResults",
                "#setSearchQuery -> [",
                "#search -> [",
                "searchMauiProperties",
                "searchBar",
                "focusKey: #searchQuery",
                "onSubmit: [ dispatch value: #search ]",
                "Results appear here. Try searching for Color or Margin."
            ],
            ["setSearchQuery", "search"]),
        new(
            "TouchBehavior",
            ["onTap:", "onLongPress:", "animateOnTap:", "hoveredScale:", "hoveredBackgroundColor:"],
            ["increaseTouchCount", "increaseLongPressCount"]),
        new(
            "ImageTouchBehavior",
            ["pressedSource:", "onTap:", "source:"],
            ["increaseTouchCount"]),
        new(
            "ByteArrayToImageSourceConverter",
            ["Http getBytes:", "data:image/png;base64,", "source: (model at: #dotNetBotImageByteArray)", "isDownloadingImage"],
            ["downloadDotNetBotImage", "downloadDotNetBotImageLoaded", "downloadDotNetBotImageFailed"]),
        new(
            "ColorsConverter",
            ["mauiColorNames", "colorConverterMetrics", "items: (model at: #colorNames)", "selectedItem: (model at: #selectedColor)", "backgroundColor: (model at: #backgroundColor)"],
            ["selectColor"]),
        new(
            "CompareConverter",
            ["Slider new", "min: 0", "max: 10", "compareConverter:", "setSliderValue", "#90EE90", "#DB7093"],
            ["setSliderValue"]),
        new(
            "DateTimeOffsetConverter",
            ["DatePicker new", "todayDateString", "asDateTimeOffsetDisplay", "setTheDate"],
            ["setTheDate"]),
        new(
            "DoubleToIntConverter",
            ["doubleToIntRatio:", "setInput", "TextField new"],
            ["setInput"]),
        new(
            "EnumToBoolConverter",
            ["Picker new", "mauiDevicePlatformNames", "enumToBoolTrueValues:", "selectPlatform", "visible:"],
            ["selectPlatform"]),
        new(
            "EnumToIntConverter",
            ["Picker new", "mauiIssueStateNames", "enumToIntIn:", "selectState", "allStates"],
            ["selectState"]),
        new(
            "ImageResourceConverter",
            ["asImageResourceFileName", "XCT.png", "MCT.png", "Image new"],
            []),
        new(
            "IndexToArrayItemConverter",
            ["indexToArrayItem:", "arrayItemIndexIn:", "Stepper new", "selectArrayItem", "stringArray"],
            ["setSelectedIndex", "selectArrayItem"]),
        new(
            "IntToBoolConverter",
            ["asIntToBool", "setNumber", "TextField new"],
            ["setNumber"]),
        new(
            "InvertedBoolConverter",
            ["(model at: #isToggled) not", "enabled: false", "setIsToggled", "Switch new"],
            ["setIsToggled"]),
        new(
            "IsEqualConverter",
            ["isEqualTo:", "Yes, it does!", "No, it doesn", "setInputValue"],
            ["setInputValue"]),
        new(
            "IsListNotNullOrEmptyConverter",
            ["notEmpty", "stringItemSource", "clearCollection", "True when the list is not null"],
            ["clearCollection"]),
        new(
            "IsListNullOrEmptyConverter",
            ["isEmpty", "stringItemSource", "clearCollection", "True when the list is null or empty"],
            ["clearCollection"]),
        new(
            "IsNotEqualConverter",
            ["isEqualTo:", "No, it does not", "Yes, it does!", "setInputValue"],
            ["setInputValue"]),
        new(
            "IsNotNullConverter",
            ["notNil", "intCheck", "listCheck -> nil", "Is Default Value Not Null"],
            []),
        new(
            "IsNullConverter",
            ["isNil", "intCheck", "listCheck -> nil", "Is Default Value Null"],
            []),
        new(
            "IsStringNotNullOrEmptyConverter",
            ["notNullOrEmpty", "setLabelText", "visible:", "nullable bool"],
            ["setLabelText"]),
        new(
            "IsStringNullOrEmptyConverter",
            ["isNullOrEmpty", "setLabelText", "visible:", "nullable bool"],
            ["setLabelText"]),
        new(
            "IsStringNotNullOrWhiteSpaceConverter",
            ["notNullOrWhiteSpace", "setLabelText"],
            ["setLabelText"]),
        new(
            "IsStringNullOrWhiteSpaceConverter",
            ["isNullOrWhiteSpace", "setLabelText"],
            ["setLabelText"]),
        new(
            "ItemTappedEventArgsConverter",
            ["John Doe", "onSelect:", "itemTapped", "Item Tapped:"],
            ["itemTapped"]),
        new(
            "ListToStringConverter",
            ["listToStringSeparator:", "ListToStringConverter", "itemSource"],
            []),
        new(
            "MathExpressionConverter",
            ["mathExpression:", "x/2", "x*5", "setSliderValue", "Stepper new"],
            ["setSliderValue"]),
        new(
            "MultiConverter",
            ["asUppercase", "isEqualTo: 'MAUI'", "setEnteredName", "enabled: false"],
            ["setEnteredName"]),
        new(
            "MultiMathExpressionConverter",
            ["multiMathValues:", "x0 + x1 + x2", ">= 60", "setX0", "Valid: Value greater than"],
            ["setX0", "setX1", "setX2"]),
        new(
            "SelectedItemEventArgsConverter",
            ["onSelect:", "handleItemSelected", "has been selected", "Item 0"],
            ["handleItemSelected"]),
        new(
            "StateToBooleanConverter",
            [
                "isEqualTo: 'Success'",
                "The supplied value of LayoutState is Success:",
                "layoutState -> 'None'",
                "changeLayout"
            ],
            ["changeLayout"]),
        new(
            "StringToListConverter",
            [
                "stringToListSeparators:",
                "#( ',' '.' ';' )",
                "Item 1,Item 2,Item 3",
                "setLabelText"
            ],
            ["setLabelText"]),
        new(
            "TextCaseConverter",
            ["asUppercase", "setInput", "Enter text here"],
            ["setInput"]),
        new(
            "VariableMultiValueConverter",
            [
                "variableMultiAll",
                "variableMultiAny",
                "variableMultiGreaterThan:",
                "isAllGroupSwitch1On",
                "setIsAllGroupSwitch1On"
            ],
            ["setIsAllGroupSwitch1On", "setIsAnyGroupSwitch1On", "setIsGreaterThanGroupSwitch1On"]),
        new(
            "FileSaver",
            [
                "permissionsGranted -> true",
                "File is saved:",
                "saveFile",
                "saveFileStatic",
                "saveFileInstance",
                "ProgressBar new",
                "progress: (model at: #progress)"
            ],
            ["saveFile", "saveFileStatic", "saveFileInstance"]),
        new(
            "FolderPicker",
            [
                "permissionsGranted -> true",
                "FolderPicker pickInitial:",
                "FolderPicker pick",
                "withCmd:",
                "folderPicked",
                "pickFolder",
                "pickFolderStatic",
                "pickFolderInstance"
            ],
            ["pickFolder", "pickFolderStatic", "pickFolderInstance"]),
        new(
            "SpeechToText",
            [
                "SpeechToText startLocale:",
                "onDevice:",
                "withCmd:",
                "SpeechToText stop",
                "toCmdKey: #speechListen",
                "Cmd cancel: #speechListen"
            ],
            ["startListen", "stopListen", "stopListenWithCanceledToken", "play"]),
        new(
            "OfflineSpeechToText",
            [
                "SpeechToText startLocale:",
                "onDevice:",
                "withCmd:",
                "SpeechToText stop",
                "toCmdKey: #speechListen"
            ],
            ["startListen", "stopListen"]),
        new(
            "ColorAnimationExtensions",
            [
                "colorConverterMetrics",
                "Watch My Background Color Change",
                "Animated to",
                "animateDone",
                "Picker new"
            ],
            ["animateDone"]),
        new(
            "KeyboardExtensions",
            [
                "Show Succeeded",
                "Hide Succeeded",
                "Soft Input Is Currently",
                "operationResult"
            ],
            ["showKeyboard", "hideKeyboard", "isKeyboardShowing"]),
        new(
            "GravatarImageSource",
            [
                "gravatarUrlDefault:",
                "MysteryPerson",
                "setEmail",
                "Picker new",
                "ImageButton new",
                "AvatarView new",
                "imageSource:"
            ],
            ["setEmail"]),
        new(
            "AvatarViewBindableProperties",
            [
                "AvatarView new",
                "text:",
                "borderColor:",
                "Michelle Rodriguez",
                "cornerRadius:"
            ],
            []),
        new(
            "AvatarViewBorders",
            [
                "AvatarView new",
                "text: 'ZS'",
                "borderWidth:",
                "borderColor: #red",
                "borderBrushStart:",
                "borderBrushEnd:"
            ],
            []),
        new(
            "AvatarViewColors",
            [
                "AvatarView new",
                "text: 'ZS'",
                "textColor:",
                "backgroundColor:",
                "borderColor:",
                "backgroundBrushStart:",
                "backgroundBrushEnd:"
            ],
            []),
        new(
            "AvatarViewDayOfWeek",
            [
                "AvatarView new",
                "text: 'MON'",
                "text: 'SUN'",
                "#ABDEE6",
                "cornerRadius: 12",
                "borderColor:"
            ],
            []),
        new(
            "AvatarViewImages",
            [
                "AvatarView new",
                "avatar_icon.png",
                "https://aka.ms/campus.jpg",
                "Set Image Source"
            ],
            ["setImageSourceButtonClicked"]),
        new(
            "AvatarViewKeyboard",
            [
                "AvatarView new",
                "text: '1'",
                "text: '0'",
                "#80AA0000",
                "#30AA0000",
                "backgroundColor: #red",
                "cornerRadius:",
                "borderColor:"
            ],
            []),
        new(
            "AvatarViewRating",
            [
                "AvatarView new",
                "strokeShape:",
                "backgroundBrushStart:",
                "avatar_icon.png",
                "https://aka.ms/campus.jpg",
                "clipWidth:"
            ],
            []),
        new(
            "AvatarViewShadows",
            [
                "AvatarView new",
                "text: 'ZS'",
                "shadowColor:",
                "shadowRadius:",
                "rotation:",
                "cornerRadius:"
            ],
            []),
        new(
            "AvatarViewShapes",
            [
                "AvatarView new",
                "text: 'ZS'",
                "cornerRadius: 24",
                "cornerRadius: 12",
                "24,24,0,0",
                "rotation:"
            ],
            []),
        new(
            "AvatarViewSizes",
            [
                "AvatarView new",
                "text: 'ZS'",
                "fontSize: 6",
                "fontSize: 24",
                "italic:",
                "bold:"
            ],
            []),
        new(
            "StylePopup",
            [
                "isPopupOpen",
                "Implicit Style",
                "Explicit Style",
                "displayImplicitStylePopup"
            ],
            ["displayImplicitStylePopup", "displayExplicitStylePopup", "closePopup"]),
        new(
            "PopupSizingIssues",
            [
                "selectedContainer",
                "VerticalStackLayout",
                "isPopupOpen",
                "showPopup"
            ],
            ["showPopup", "selectContainer", "closePopup"]),
        new(
            "ShowPopupInOnAppearing",
            [
                "hasPopupBeenShown",
                "showAppearingPopup",
                "Appearing popup shown once"
            ],
            ["showAppearingPopup", "closePopup"]),
        new(
            "Popups",
            [
                "isPopupOpen",
                "allowOutsideDismiss",
                "handleSimplePopupButtonClicked",
                "Simple Popup",
                "handleOpenedEventSimplePopupButtonClicked",
                "Cmd delay:",
                "openedEvent",
                "Opened Event Popup",
                "handleReturnResultPopupButtonClicked",
                "isAlertOpen",
                "Popup Result Returned",
                "Close button tapped",
                "Closed without the CLOSE button",
                "navigateTo",
                "PopupPosition"
            ],
            [
                "handleSimplePopupButtonClicked",
                "handleOpenedEventSimplePopupButtonClicked",
                "openedEventTick",
                "sampleMsg",
                "handleReturnResultPopupButtonClicked",
                "closeReturnResult",
                "closeAlert",
                "closePopup",
                "closePopupOutside",
                "handlePopupPositionButtonClicked"
            ]),
        new(
            "PopupPosition",
            [
                "displayPopup",
                "lastPopupPosition",
                "isPopupOpen",
                "putImmutable: true"
            ],
            ["displayPopup", "closePopup"]),
        new(
            "AppTheme",
            [
                "isDarkTheme",
                "userAppTheme:",
                "AppThemeBinding",
                "switch_Toggled",
                "Light theme"
            ],
            ["switch_Toggled"]),
        new(
            "NavigationBar",
            [
                "redSliderValue",
                "navigationBarStyle",
                "setRed",
                "setStyle"
            ],
            ["setRed", "setGreen", "setBlue", "setStyle"]),
        new(
            "MediaElement",
            [
                "isPlaying",
                "Playing",
                "playClicked",
                "pauseClicked"
            ],
            ["playClicked", "pauseClicked", "stopClicked", "muteClicked"]),
        new(
            "DrawingView",
            [
                "DrawingView new",
                "addNewLine",
                "Cleared lines",
                "lineColor:"
            ],
            ["addNewLine", "clearLines", "loadPointsButtonClicked"]),
        new(
            "CameraView",
            [
                "CameraView new",
                "isPreviewing:",
                "captureSeq:",
                "startCameraPreview",
                "stopCameraPreview"
            ],
            ["startCameraPreview", "stopCameraPreview", "captureImage"]),
        new(
            "ImageView",
            [
                "selectedImage",
                "dotnet_bot.png",
                "selectImage"
            ],
            ["selectImage"]),
        new(
            "SemanticOrderView",
            [
                "Reordered for accessibility",
                "Default order",
                "reorder"
            ],
            ["reorder", "resetOrder"]),
        new(
            "RatingViewXaml",
            [
                "maximumRatings",
                "incRating",
                "Rating "
            ],
            ["incRating", "decRating", "incMax", "decMax"]),
        new(
            "ChangeStateWithAnimation",
            [
                "Cmd animate: #animationGrid",
                "animationGridAfterOut",
                "canAnimationStateChange"
            ],
            [
                "changeStateWithFadeAnimation",
                "changeStateWithCustomAnimation",
                "animationGridAfterOut",
                "animationGridAfterIn"
            ]),
        new(
            "EasingCard",
            [
                "EasingCard new",
                "pathData:",
                "easing: #BounceIn",
                "onDoubleTap:",
                "openEasingEditor",
                "EasingTrack new",
                "playEasing",
                "M1 84",
                "WrapStack new",
                "Custom easings",
                "👆"
            ],
            [
                "openEasingEditor",
                "closeEasingEditor",
                "playEasing",
                "resetEasing",
                "easingPlayDone"
            ]),
        new(
            "FlexLayoutColumnCard",
            [
                "DockPanel new",
                "fillHeight",
                "dock: #bottom",
                "Learn more",
                "seatedmonkey.jpg",
                "Seated Monkey",
                "orientation: #both"
            ],
            []),
        new(
            "ControlTemplateHome",
            [
                "TemplateBinding",
                "RelativeSource binding",
                "ContentPresenter",
                "Change template at runtime",
                "#7C5CFF",
                "#0D9488",
                "fontFamily: 'MaterialIcons'",
                "columnWidths: 'auto,*,auto'",
                "color: '#6B6682'; alignment: #center; margin: '0,0,-5,0'",
                "#pushPage",
                "hidesNavBar:",
                "Control templates",
                "Ellipse new",
                "#1AFFFFFF",
                "#12FFFFFF",
                "width: 240",
                "Overlay new",
                "alignment: #start"
            ],
            ["pushPage", "pop"]),
        new(
            "ControlTemplateCard",
            [
                "John Doe",
                "man.png",
                "Jane Doe",
                "dotnet_bot.png",
                "shadowRadius: 16",
                "shadowColor:",
                "Page local",
                "deletePerson",
                "(item at: #name)"
            ],
            []),
        new(
            "ControlTemplateChrome",
            [
                "MyApp",
                "spacing: 0",
                "underline",
                "#openUrl",
                "learn.microsoft.com",
                "Change Theme",
                "#changeTheme"
            ],
            ["changeTheme"]),
        new(
            "AnimationsHome",
            [
                "backgroundBrushStart:",
                "backgroundBrushEnd:",
                "#4521C2",
                "#2563EB",
                "openDrill",
                "navigateTo",
                "drillModel",
                "Fade",
                "FadeToAsync animates Opacity",
                "Easings",
                "FadePageApp",
                "EasingsPageApp",
                "drillView:",
                "closeDrill"
            ],
            [
                "openDrill",
                "closeDrill",
                "drillMsg"
            ]),
        new(
            "FadeToAsync",
            [
                "ghost.png",
                "Say goodbye",
                "animationKey: #botImg",
                "fadeTo",
                "fadePhase",
                "clickedAsync",
                "fadeGhostBack",
                "#512BD4",
                "cornerRadius: 14",
                "cornerRadius: 24",
                "Overlay new",
                "fillKind: #radial",
                "#59EC4899",
                "#00EC4899"
            ],
            [
                "clickedAsync",
                "fadeGhostBack",
                "fadeGhostDone"
            ]),
        new(
            "RotateToAsync",
            [
                "dotnet_bot.png",
                "Flip",
                "animationKey: #botImg",
                "rotateTo",
                "translateTo",
                "parallel",
                "animPhase",
                "clickedAsync",
                "botAnimLand",
                "CubicInOut"
            ],
            [
                "clickedAsync",
                "botAnimLand",
                "botAnimDone"
            ]),
        new(
            "ColorTo",
            [
                "Change the mood",
                "dotnet_bot.png",
                "animationKey: #pageBg",
                "colorTo",
                "pageBackground",
                "animTargetHex",
                "Random rgbHex",
                "clickedAsync",
                "colorPageDone"
            ],
            [
                "clickedAsync",
                "colorPageDone"
            ]),
        new(
            "LifeBoard",
            [
                "LifeBoard new",
                "boardKey: #life",
                "boardGeneration:",
                "isRunning:",
                "tickMs: 250",
                "onStopped:",
                "liveColor:",
                "deadColor:",
                "runLabel",
                "equalChildren: true",
                "rowWeight: 0",
                "rowWeight: 1"
            ],
            [
                "runButtonClicked",
                "clearButtonClicked",
                "lifeStopped",
                "aboutButtonClicked",
                "closeAbout"
            ]),
        new(
            "BugBoard",
            [
                "BugBoard new",
                "boardKey: #board",
                "boardGeneration:",
                "height: 360",
                "onFlagged:",
                "onStarted:",
                "onEnded:",
                "flaggedTileCount",
                "timeText",
                "showPlayAgain",
                "gameRibbon",
                "Play another",
                "Tap to flag",
                " / ",
                "bugs",
                "Overlay new",
                "visible: (((model at: #gameRibbon) asString) = 'congrats')",
                "visible: ((model at: #showPlayAgain) == true)",
                "padding: '20,0'",
                "margin: '0,110,0,0'",
                "animationKey: #consolationRibbon",
                "animationKey: #playAgainBtn",
                "Cmd animate: #consolationRibbon",
                "Cmd animate: #playAgainBtn",
                "SpringOut",
                "boardEndShowPlay"
            ],
            [
                "boardFlagged",
                "boardStarted",
                "boardTick",
                "boardEnded",
                "boardEndShowPlay",
                "playAgainButtonClicked"
            ]),
        new(
            "TypewriterChrome",
            [
                "fontFamily: 'SpecialElite'",
                "characterSpacing: 2",
                "characterSpacing: 1",
                "placeholderColor:",
                "strokeDashArray: '5,4'",
                "rotation: -8"
            ],
            []),
        new(
            "RecipeCategoryChrome",
            [
                "contentLayout: #top",
                "contentSpacing: 0",
                "minimumWidth: 150",
                "fontSize: 24",
                "searchBar",
                "placeholderColor:"
            ],
            []),
        new(
            "ImageAspectFill",
            [
                "aspect: #fill"
            ],
            []),
        new(
            "DoughnutChart",
            [
                "DoughnutChart new"
            ],
            []),
        new(
            "MicrochartsGaugeCharts",
            [
                "RadialGaugeChart new",
                "BarGaugeChart new",
                "#temperatureMinimum -> 60",
                "#lightCurrent -> 80",
                "minimum: (model at: #temperatureMinimum)",
                "current: (model at: #lightCurrent)",
                "unit: '°'",
                "unit: '%'"
            ],
            []),
        new(
            "ImageAspectFit",
            [
                "aspectFit"
            ],
            []),
        new(
            "FlyoutDetailToolbar",
            [
                "(name = 'mainView') ifTrue:",
                "ic_card.png",
                "#openDoor"
            ],
            []),
        new(
            "InsertPageBeforeNavStack",
            [
                "pageKey:",
                "NavStackChrome withNav:",
                "focusKey: #username",
                "#login ->",
                "isPassword: true",
                "match:",
                "new init) at: #isDarkTheme",
                "userAppTheme: (((model at: #isDarkTheme) == true) ifTrue: [ #dark ] ifFalse: [ #light ])",
                "backgroundColor: '{AppThemeBinding Light=#F6F5FA, Dark=#0F0E14}'"
            ],
            []),
        new(
            "PushPopNavStack",
            [
                "NavStackChrome withNav:",
                "nowUniversalSortableString",
                "#navigateButtonClicked",
                "Jane Doe",
                "#stack ->",
                "applyToScroll:",
                "DockPanel new",
                "fillHeight: true",
                "dock: #top",
                "new init) at: #isDarkTheme",
                "userAppTheme: (((model at: #isDarkTheme) == true) ifTrue: [ #dark ] ifFalse: [ #light ])",
                "backgroundColor: '{AppThemeBinding Light=#F6F5FA, Dark=#0F0E14}'",
                "color: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'"
            ],
            ["navigateButtonClicked", "pop"]),
        new(
            "LoginFlowLook",
            [
                "isPassword: true",
                "DockPanel new",
                "USERNAME",
                "NAVIGATIONPAGE",
                "Demo account: Xamarin / password",
                "padding: '20,8,20,24'",
                "fontFamily: 'MaterialIcons'"
            ],
            []),
        new(
            "PushModalPage",
            [
                "items inject:",
                "into: [ :col :item |",
                "#pushModal",
                "Jane Doe",
                "dismissButtonClicked",
                "item at: #name",
                "#page ->",
                "ModalPageChrome withModal:",
                "withModalPop:",
                "modalPopFinished",
                "stackBase:",
                "modalSlideUp"
            ],
            ["pushModal", "modalPopFinished"]),
        new(
            "ModalPageChrome",
            [
                "ModalPageChrome class >> withModal:",
                "withModalPop:",
                "applyToPage:",
                "stackBase: basePage modal: modalPage model: model",
                "Overlay new",
                "Anim modalSlideUp",
                "Anim modalSlideDown",
                "Cmd animate: #modalPage",
                "Cmd delay: 320"
            ],
            []),
        new(
            "VerticalOptionsCenter",
            [
                "verticalAlignment: #center"
            ],
            []),
        new(
            "AutoStarAutoGridRow",
            [
                "DockPanel new",
                "dock: #left",
                "dock: #right",
                "spacing: 14",
                "Jane Doe"
            ],
            []),
        new(
            "GridMixedTracks",
            [
                "Grid new",
                "columnWidths: 'auto,*,100'",
                "rowHeights: 'auto,*,100'",
                "rowSpan: 2",
                "columnSpan: 2",
                "Autosized cell",
                "Leftover space",
                "Span 2 columns",
                "Fixed 100x100"
            ],
            []),
        new(
            "LabelColorResourceName",
            [
                "text: 'Green'",
                "text: 'Blue'",
                "backgroundColor: '#16A34A'",
                "backgroundColor: '#3B82F6'"
            ],
            []),
        new(
            "ButtonClickCounter",
            [
                "#buttonClicked -> [",
                "#clickCount",
                "#clickStatus",
                "button click",
                "Click Me!",
                "onTap: [ dispatch value: #buttonClicked ]"
            ],
            []),
        new(
            "EditorMultiline",
            [
                "multiline: true",
                "Type as many lines as you like."
            ],
            []),
        new(
            "ImageButtonClickCounter",
            [
                "#imageButtonClicked -> [",
                "#imageButtonClickCount",
                "#imageButtonClickStatus",
                "ImageButton click",
                "dotnet_bot.png",
                "height: 160",
                "onTap: [ dispatch value: #imageButtonClicked ]"
            ],
            []),
        new(
            "PickerColorItems",
            [
                "#('Aqua'",
                "title: 'Color'",
                "items: (model at: #colorNames)",
                "onSelect: [ :item | dispatch value: #{ #type -> #selectColor. #value -> item asString } ]",
                "colorConverterMetrics",
                "#backgroundColor"
            ],
            ["selectColor"]),
        new(
            "SizedCardZeroPadding",
            [
                "width: 44",
                "height: 44",
                "padding: 0",
                "JD"
            ],
            []),
        new(
            "DecimalKeypadCommands",
            [
                "beginsWith:",
                "copyFrom:",
                "enabled:",
                "\ue14a",
                "#backspace",
                "#digit"
            ],
            ["clear", "backspace", "digit"]),
        new(
            "PersonEntryCommands",
            [
                "addImmutable:",
                "enabled:",
                ", age ",
                "People you submit appear here."
            ],
            ["new", "submit", "cancel"]),
        new(
            "DeleteEmployeeCommand",
            [
                "John Doe",
                "select:",
                "#deleteEmployee",
                "#value -> item"
            ],
            ["deleteEmployee"]),
        new(
            "CardViewExpander",
            [
                "John Doe",
                "cardVisible",
                "hideCardVisible",
                "visible:",
                "\ue7fd"
            ],
            []),
        new(
            "SeparatorHairline",
            [
                "height: 1",
                "#E3E0EC"
            ],
            []),
        new(
            "BoxViewSelfHeight",
            [
                "width: 200",
                "height: 200",
                "#F43F5E"
            ],
            []),
        new(
            "DataTemplateHome",
            [
                "Data templates",
                "#pushPage",
                "No data template",
                "Inline template",
                "Template from a type",
                "Template selector",
                "#7C5CFF",
                "\ue26c",
                "\ue8ef",
                "\ue75e",
                "\uf184",
                "fontFamily: 'MaterialIcons'",
                "backgroundColor: '{AppThemeBinding Light=#FFFFFF, Dark=#1D1B27}'",
                "borderColor: '{AppThemeBinding Light=#E3E0EC, Dark=#353146}'",
                "color: '{AppThemeBinding Light=#17151F, Dark=#F4F2FA}'",
                "color: '{AppThemeBinding Light=#5B5670, Dark=#ADA8BF}'",
                "color: '{AppThemeBinding Light=#6B6682, Dark=#8C879F}'"
            ],
            []),
        new(
            "DataTemplateLists",
            [
                "'Steve'",
                "'John'",
                "columnWidths: 'auto,0.5*,0.2*,0.3*'",
                "fontFamily: 'InterBold'",
                "\ue7fd",
                "#0D9488",
                "itemRows:",
                "dateOfBirthYear",
                "11/20/1985",
                ">= 1980",
                "#16A34A",
                "#F43F5E",
                "Kath",
                "France",
                "rowSpan: 2",
                "columnWidths: 'auto,*,auto'",
                "#items -> #( 'Steve' 'John' )"
            ],
            []),
        new(
            "DataBindingHome",
            [
                "demos of bindings",
                "orientation: #horizontal",
                "horizontalScrollBarVisibility: #never",
                "demoFilterChips:",
                "demoGallery:",
                "applyDemoFilter:",
                // The definition, not only the self send (Kotlin installDebug: Unresolved reference).
                ">> applyDemoFilter: model [",
                "#searchDemos",
                "#selectDemoFilter",
                "#pushPage",
                "Code binding",
                "Basic bindings",
                "#demoCount -> 2",
                "#selectedFilter -> 'All'",
                "No demos found",
                "fontFamily: 'MaterialIcons'"
            ],
            ["searchDemos", "selectDemoFilter"]),
        new(
            "HslColorSelector",
            [
                "Card new",
                "backgroundColor: (model at: #color)",
                "#name -> 'Sienna'",
                "hexFromHsl: (msg at: #value) saturation:",
                "nearestColorName",
                "asFixed2",
                "Hue = ",
                "Light=#512BD4",
                "Light=#948EA8"
            ],
            ["setHue", "setSaturation", "setLuminosity"]),
        new(
            "RgbColorSelector",
            [
                "Card new",
                "backgroundColor: (model at: #color)",
                "#name -> 'Gray'",
                "hexFromRgb: (msg at: #value) green:",
                "nearestColorName",
                "asHex2",
                "doubleToIntRatio: 255",
                "Blue = ",
                "Light=#512BD4",
                "Light=#948EA8"
            ],
            ["setRed", "setGreen", "setBlue"]),
        new(
            "NamedSliderRotation",
            [
                "rotation: (model at: #sliderValue)",
                "max: 360",
                "#setSliderValue",
                "#sliderValue -> 0"
            ],
            ["setSliderValue"]),
        new(
            "ReverseOpacityBinding",
            [
                "#opacity -> 1",
                "opacity: (model at: #opacity)",
                "value: (model at: #opacity)",
                "#setOpacity"
            ],
            ["setOpacity"]),
        new(
            "SwitchBoolConverter",
            [
                "isOn: (model at: #switch1)",
                "Of course!",
                "No way!",
                "#setSwitch1",
                "#15803D",
                "#E11D48",
                "Indubitably!",
                "InterBoldItalic",
                "InterRegular",
                "italic:"
            ],
            ["setSwitch1", "setSwitch2", "setSwitch3"]),
        new(
            "BindingNullFallback",
            [
                "Location unknown",
                "red_question_mark.png",
                "Baboon",
                "#collectionViewSelectionChanged"
            ],
            ["collectionViewSelectionChanged"]),
        new(
            "NamedColorStaticList",
            [
                "mauiNamedColorCatalog",
                "friendlyName",
                "#collectionViewSelectionChanged",
                "backgroundColor: (model at: #color)"
            ],
            ["collectionViewSelectionChanged"]),
        new(
            "BoxViewFilledRectangle",
            [
                "Card new",
                "backgroundColor: '#0284C7'",
                "cornerRadius: 24",
                "width: 150",
                "height: 150",
                "padding: 0",
                "borderThickness: 0"
            ],
            []),
        new(
            "BorderAsymmetricCorner",
            [
                "cornerRadius: '40,0,0,40'",
                "alignment: #center",
                "verticalAlignment: #center",
                "borderThickness: 4",
                ".NET MAUI"
            ],
            []),
        new(
            "AbsoluteLayout",
            [
                "AbsoluteLayout new",
                "layoutBounds:",
                "layoutFlags: #positionProportional",
                "AbsoluteLayout"
            ],
            []),
        new(
            "PageScopedImplicitButton",
            [
                "text: 'Search'",
                "Light=#512BD4",
                "fontSize: 28",
                "Light=#ECE7FF"
            ],
            []),
        new(
            "ButtonPressedChrome",
            [
                "pressedBackgroundColor:",
                "#3E1DB0",
                "pressedOpacity: 0.7"
            ],
            []),
        new(
            "ButtonDisabledChrome",
            [
                "enabled: false",
                "disabledBackgroundColor:",
                "disabledForegroundColor:",
                "#EFEDF6",
                "#B3AEC2",
                "asIntToBool"
            ],
            []),
        new(
            "LocalizedResxStrings",
            [
                "text: (LocalizedStrings localized: #NotesTitle)",
                "placeholder: (LocalizedStrings localized: #NotesPlaceholder)",
                "text: (LocalizedStrings localized: #AddButton)",
                "#AddButton -> 'Add Note'",
                "#NotesPlaceholder -> 'e.g. Get Milk'",
                "currentUiCultureNativeName",
                "source: 'flag.png'",
                "#pushPage",
                "#rtlFlow",
                "flowDirection:",
                "fonticon:",
                "#addNote",
                "focusKey: #noteText",
                "#setNoteText"
            ],
            []),
        new(
            "BorderZeroPadding",
            [
                "Card new",
                "padding: 0",
                "cornerRadius: 8",
                "source: 'flag.png'",
                "width: 100"
            ],
            []),
        new(
            "BlazorWebView",
            [
                "WebView new",
                "source: 'asset://blazor/index.html'"
            ],
            []),
        new(
            "DockPanelSpacingZero",
            [
                "DockPanel new",
                "spacing: 0"
            ],
            []),
        new(
            "StaticCollectionXStatic",
            [
                "Abyssinian",
                "Ethiopia",
                "itemRows:"
            ],
            []),
        new(
            "ApplicationItemTemplate",
            [
                "Abyssinian",
                "cat.png",
                "›"
            ],
            []),
        new(
            "ContentViewRoot",
            [
                "ABOUT",
                "globe.png",
                "(model at: #name)"
            ],
            []),
        new(
            "ShellChromeHub",
            [
                "Flyout new",
                "Hamburger new",
                "#toggleFlyout",
                "Abyssinian",
                "Search cats"
            ],
            ["toggleFlyout", "closeFlyout"]),
        new(
            "TriggersParity",
            [
                "focusBackgroundColor:",
                "#F59E0B",
                "focusForegroundColor:",
                "focusPlaceholderColor:",
                "enabled:",
                "tryParseFloat",
                "animateOnFocus:",
                // FadeTriggerAction EnterActions/ExitActions — colors read from the TriggerAction C#.
                "animateOnFocus: #{ #kind -> #colorTo. #background -> '#FF00FF'. #ms -> 1000. #easing -> #Linear",
                "animateOnBlur: #{ #kind -> #colorTo. #background -> '#FFFFFF'",
                "animateOnTap:",
                "ResponsiveStack new",
                "Screen width",
                "Running on",
                "maxWidth:",
                "#popupKind",
                "ModalLayer new",
                "#5B21B6"
            ],
            []),
        // CreateHandlerDemo Video: UriVideoSource StaticResource, nested ResourceVideoSource OnPlatform
        // (iOS/MacCatalyst file for Live), AutoPlay / AreTransportControlsEnabled / IsLooping, and
        // x:Array rows whose VideoSource is App.xaml markup. Hosts: HOST_PARITY: VideoPlayback.
        new(
            "VideoPlayback",
            [
                "Video new source: 'https://example.com/bunny.mp4'; autoPlay: false; transportControls: false",
                "Video new source: 'AppleVideo.mp4'; isLooping: true",
                "#videoSource -> 'https://example.com/sintel.mp4'"
            ],
            []),
        // MAUI Video driven from code-behind (Play / Pause / Stop), Status DataTriggers on x:Static VideoStatus,
        // and a Slider subclass bound to Duration + Position. Status / position flow back through host events;
        // transport and seek flow out through playState: / seekTo:. Hosts: HOST_PARITY: VideoTransport.
        new(
            "VideoTransport",
            [
                "#status -> #notReady",
                "playState: (model at: #playState)",
                "onStatusChanged: [ :s | dispatch value: #{ #type -> #videoStatus. #value -> s } ]",
                "seekTo: (model at: #seekTo)",
                "onPositionChanged: [ :p | dispatch value: #{ #type -> #videoPosition. #value -> p } ]",
                "onDurationChanged: [ :d | dispatch value: #{ #type -> #videoDuration. #value -> d } ]",
                "text: (((model at: #status) == #playing) ifTrue: [ 'Pause' ] ifFalse: [ 'Play' ])",
                "enabled: (((model at: #status) == #notReady) ifTrue: [ false ] ifFalse: [ true ])",
                "visible: (((model at: #status) == #notReady) ifTrue: [ true ] ifFalse: [ false ])",
                "#playPauseButtonClicked -> [",
                "ifTrue: [ model at: #playState putImmutable: #pause ]",
                "model at: #playState putImmutable: #stop",
                "sliderKey: #videoPosition",
                "onChange: [ :v | dispatch value: #{ #type -> #videoSeek. #value -> v } ]",
                "text: ((model at: #position) asString)",
                ">> videoClock: secs ["
            ],
            []),
        // MAUI MediaPicker.PickVideosAsync + FileVideoSource in a Clicked handler → Button pickMedia: #video;
        // the empty-state DataTrigger Value="{x:Null}" reads the same #source. Hosts: HOST_PARITY: MediaPick.
        new(
            "MediaPickVideo",
            [
                "pickMedia: #video",
                "onMediaPicked: [ :path | dispatch value: #{ #type -> #mediaPicked. #value -> path } ]",
                "#mediaPicked -> [",
                "model at: #source putImmutable: (msg at: #value)",
                "Video new source: (model at: #source) asString",
                "visible: (((model at: #source) asString isEmpty) ifTrue: [ true ] ifFalse: [ false ])"
            ],
            []),
        // SelectionChanged sets video.Source = (UriVideoSource)Application.Current.Resources[key] from an
        // x:String row: rows carry the resolved URL; the tap copies it into #source.
        new(
            "VideoSourceSelection",
            [
                "#{ #value -> 'Big Buck Bunny'. #videoSource -> 'https://example.com/bunny.mp4' }",
                "model at: #source putImmutable: ((msg at: #value) at: #videoSource)",
                "Video new source: (model at: #source) asString"
            ],
            []),
        // PushModalAsync apps still select ListView TwoWay SelectedItem rows (Booking suggestions)
        // instead of treating every row tap as #pushModal. Next navigates after a city is chosen.
        new(
            "ListViewTwoWaySelectedItem",
            [
                "#selectSuggestion -> [",
                "onTap: [ dispatch value: #{ #type -> #selectSuggestion. #value -> item } ]",
                "model at: #suggestion putImmutable:",
                "#next -> ["
            ],
            ["selectSuggestion", "next"]),
        // PushModalAsync apps still honor ListView ItemTappedCommand (Booking hotels)
        // instead of treating every row tap as #pushModal. Selecting a hotel opens the detail page.
        new(
            "ListViewItemTappedCommand",
            [
                "#hotelSelected -> [",
                "onTap: [ dispatch value: #{ #type -> #hotelSelected. #value -> item } ]",
                "addImmutable: #bookingHotelView"
            ],
            ["hotelSelected"]),
        // RowDefinition Height as OnPlatform GridLength (Booking hotel parallax spacer)
        // must keep the Android/desktop pixel track, not fall back to *.
        new(
            "GridOnPlatformRowHeight",
            [
                "rowHeights: '400,60,*'"
            ],
            []),
        // Constructor SetMyHotel() leaves the hotel tab selected when the detail page opens.
        new(
            "ConstructorSetsBoolDefault",
            [
                "#myHotel -> true"
            ],
            []),
        // Empty Grid tab hairline / selected underline must keep HeightRequest and VerticalOptions End.
        new(
            "EmptyGridTabUnderline",
            [
                "Card new",
                "height: 1",
                "height: 2",
                "verticalAlignment: #end",
                "margin: '24,1'"
            ],
            []),
        // ServiceNameToIconConverter maps a service Name to ic_*.png.
        new(
            "ServiceNameToIconConverter",
            [
                "asServiceIcon",
                "Image new"
            ],
            []),
        // CheckInTimeConverter formats hotel check-in/out as HH:mm tt.
        new(
            "CheckInTimeConverter",
            [
                "asCheckInTime"
            ],
            []),
        // BOOK NOW ShowConfirmAsync opens a Yes/No popup; Yes sets HasBooking and returns to Main.
        new(
            "ShowConfirmBooking",
            [
                "#popupKind putImmutable: #alertYesNo",
                "#popupTitle putImmutable: 'Booking'",
                "#popupAccept ->",
                "#hasBooking putImmutable: true",
                "#( ) addImmutable: #mainView",
                "ModalLayer new"
            ],
            ["booking"]),
        new(
            "SKCanvasView",
            [
                "backgroundColor: #transparent",
                "borderThickness: 0"
            ],
            []),
        new(
            "HorizontalListView",
            [
                "orientation: #horizontal",
                "galleryPhotos"
            ],
            []),
        new(
            "BorderlessEntryEffect",
            [
                "TextField new",
                "borderThickness: 0"
            ],
            []),
        new(
            "MultilineButtonEffect",
            [
                "Button new",
                "Start Smart Shopping"
            ],
            []),
        new(
            "TouchEffect",
            [
                "onTap:"
            ],
            []),
        new(
            "XamarinMergedDictionaries",
            [
                "#2F4B66",
                "BrandonGrotesque"
            ],
            []),
        new(
            "MaterialFrame",
            [
                "Card new",
                "imageUrl"
            ],
            []),
        // ShellFlyoutSample look (Flyout + Hamburger + hierarchy cards) is locked by
        // sibling ShellFlyoutSampleLogicTests + BundledResolvedGaps/AppShell.md catalog fill.
        // DisplayAlert / ActionSheet / Prompt: catalog fill locked by
        // DisplayAlertActionSheetPromptBundledTests (migrate emits no hollow stubs yet).
        // Code-only C# reflection page (ClassHierarchy): MauiClassHierarchyExtractor +
        // TalkDSLMvuEmitter.EmitCodeOnlyClassHierarchy locked by
        // CodeOnlyClassHierarchy_remigrate_emits_hierarchy_tree_and_theme_chrome.
    ];

    /// <summary>
    /// Age Signals platform bindings written beside Shared when a MAUI project has the Play package
    /// or AgeSignalService.*.cs. Asserted by MauiBehaviorRemigrateContractTests.
    /// </summary>
    public static IReadOnlyList<string> AgeSignalsPlatformFiles { get; } =
    [
        "Platforms/iOS/AgeSignalsNative.ios.st",
        "Platforms/Windows/AgeSignalsNative.win.st",
        "Platforms/iOS/AgeSignalsAppleBridge.swift",
        "Platforms/Windows/AgeSignalsWindowsBridge.cs",
        "Platforms/Windows/AgeSignalsMauiServiceAdapter.cs"
    ];
}
