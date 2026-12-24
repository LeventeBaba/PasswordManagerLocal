using System.Globalization;
using Avalonia.Media.Imaging;
using PasswordManagerLocal.Common.Frontend.Information.About;
using PasswordManagerLocal.Common.Frontend.Information.Privacy;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.Services.QrCodes;
using ReactiveUI;
using ReactiveUI.Primitives;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Information;

public sealed class AboutViewModel : ViewModelBase
{
    private const string CreatorName = "Levente Baba";
    private static readonly Uri MicrosoftStoreUri = new("https://apps.microsoft.com/store/detail/9PHD2PXVG4GN?cid=DevShareMCLPCS");
    private static readonly Uri GooglePlayUri = new("https://play.google.com/store/apps/details?id=com.leventebaba.passwordmanagerlocal.demo");
    private static readonly Dictionary<string, (string HeadingKey, string[] ItemKeys)[]> ReleaseNotes = new()
    {
        ["1.1.0"] =
        [
            ("About_ReleaseNotes_1_1_0_Upgrading",
            [
                "About_ReleaseNotes_1_1_0_LocalUpgrade",
                "About_ReleaseNotes_1_1_0_SyncCompatibility"
            ]),
            ("About_ReleaseNotes_WhatsNew",
            [
                "About_ReleaseNotes_1_1_0_OptionalProfileFields",
                "About_ReleaseNotes_1_1_0_StoreLinks"
            ]),
            ("About_ReleaseNotes_Improvements",
            [
                "About_ReleaseNotes_1_1_0_BackgroundSync",
                "About_ReleaseNotes_1_1_0_DeviceDisconnection",
                "About_ReleaseNotes_1_1_0_DeletionDelivery",
                "About_ReleaseNotes_1_1_0_StorageRecovery",
                "About_ReleaseNotes_1_1_0_ProfileRepair"
            ])
        ]
    };

    private readonly string? _applicationVersion;
    private readonly DateTime? _buildTimestampUtc = ApplicationVersionInfo.GetBuildTimestampUtc();
    private string? _selectedReleaseVersion;
    private Bitmap? _storeQrCode;
    private bool _isStoreQrCodeVisible;

    public AboutViewModel(
        UiPreferencesService uiPreferences,
        string? applicationVersion,
        Action navigateBack,
        Action navigateToLicenses,
        bool areLicensesAvailable)
        : base(uiPreferences)
    {
        ArgumentNullException.ThrowIfNull(navigateBack);
        ArgumentNullException.ThrowIfNull(navigateToLicenses);
        _applicationVersion = string.IsNullOrWhiteSpace(applicationVersion)
            ? null
            : applicationVersion.Trim();
        AreLicensesAvailable = areLicensesAvailable;
        NavigateBackCommand = Own(ReactiveCommand.Create(navigateBack));
        NavigateToLicensesCommand = Own(ReactiveCommand.Create(navigateToLicenses));
        ToggleStoreQrCodeCommand = Own(ReactiveCommand.Create(ToggleStoreQrCode));
        SaveStoreQrImageCommand = Own(ReactiveCommand.CreateFromTask(SaveStoreQrImageAsync));
    }

    public ReactiveCommand<RxVoid, RxVoid> NavigateBackCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> NavigateToLicensesCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> ToggleStoreQrCodeCommand { get; }
    public ReactiveCommand<RxVoid, RxVoid> SaveStoreQrImageCommand { get; }
    public bool AreLicensesAvailable { get; }

    public Uri SourceCodeUri { get; } = new("https://github.com/LeventeBaba/PasswordManagerLocal");
    public Uri ProjectLicenseUri { get; } = new("https://github.com/LeventeBaba/PasswordManagerLocal/blob/master/LICENSE.txt");
    public Uri CreatorProfileUri { get; } = new("https://github.com/LeventeBaba");
    public Uri OnlinePrivacyPolicyUri => PrivacyPolicyLinks.ForLanguage(CurrentLanguage);
    public Uri FeedbackEmailUri { get; } = new($"mailto:{ApplicationBranding.DeveloperEmail}");
    public string FeedbackEmail => ApplicationBranding.DeveloperEmail;
    public Uri OtherPlatformStoreUri => IsAndroidUi ? MicrosoftStoreUri : GooglePlayUri;
    public Bitmap? StoreQrCode => _storeQrCode;
    public bool IsStoreQrCodeVisible => _isStoreQrCodeVisible;

    public string Title => GetTranslation("About_Title");
    public string Subtitle => GetTranslation("About_Subtitle");
    public string BackLabel => GetTranslation("Common_Back");
    public string ApplicationName => ApplicationBranding.DisplayName;
    public string ProductDescription => GetTranslation("About_ProductDescription");
    public string VersionText => _applicationVersion is null
        ? GetTranslation("About_Version_Unavailable")
        : string.Format(
            CultureInfo.CurrentCulture,
            GetTranslation("About_Version_Format"),
            _applicationVersion);
    public string BuildTimeText => _buildTimestampUtc is { } timestamp
        ? string.Format(
            CultureInfo.GetCultureInfo(CurrentLanguage == AppLanguage.Hungarian ? "hu-HU" : "en-US"),
            GetTranslation("About_BuildTime_Format"),
            timestamp)
        : GetTranslation("About_BuildTime_Unavailable");
    public string DevelopmentNotice => GetTranslation("About_DevelopmentNotice");
    public string ReleaseNotesTitle => GetTranslation("About_ReleaseNotes_Title");
    public string ReleaseVersionPickerLabel => GetTranslation("About_ReleaseNotes_VersionPicker");
    public IReadOnlyList<string> ReleaseVersions { get; } = [.. ReleaseNotes.Keys.OrderByDescending(Version.Parse)];

    public string? SelectedReleaseVersion
    {
        get => _selectedReleaseVersion;
        set
        {
            if (_selectedReleaseVersion == value)
                return;

            this.RaiseAndSetIfChanged(ref _selectedReleaseVersion, value);
            this.RaisePropertyChanged(nameof(ReleaseNoteSections));
        }
    }

    public IReadOnlyList<ReleaseNoteSection> ReleaseNoteSections =>
        SelectedReleaseVersion is { } version && ReleaseNotes.TryGetValue(version, out var sections)
            ? sections.Select(section => new ReleaseNoteSection(
                GetTranslation(section.HeadingKey), section.ItemKeys.Select(GetTranslation).ToArray())).ToArray()
            : [];

    public string OtherPlatformTitle => GetTranslation("About_OtherPlatform_Title");
    public string OtherPlatformStoreLabel => GetTranslation(IsAndroidUi
        ? "About_OtherPlatform_MicrosoftStore"
        : "About_OtherPlatform_GooglePlay");
    public string ToggleStoreQrCodeLabel => GetTranslation(IsStoreQrCodeVisible
        ? "About_OtherPlatform_HideQrCode"
        : "About_OtherPlatform_ShowQrCode");
    public string SaveQrImageLabel => GetTranslation("QrImage_Save");
    public string StoreQrCodeLabel => string.Format(
        CultureInfo.CurrentCulture, GetTranslation("About_OtherPlatform_QrCode_Format"), OtherPlatformStoreLabel);
    public string SecurityTitle => GetTranslation("About_Security_Title");
    public string SecurityDescription => GetTranslation("About_Security_Description");
    public string OnlinePrivacyPolicyLabel => GetTranslation("Privacy_OpenOnline");
    public string DatabaseProtectionDescription => GetTranslation("About_Security_DatabaseProtection");
    public string ProjectTitle => GetTranslation("About_Project_Title");
    public string CreatorText => string.Format(
        CultureInfo.CurrentCulture, GetTranslation("About_Creator_Format"), CreatorName);
    public string ProjectDescription => GetTranslation("About_Project_Description");
    public string SourceCodeLabel => GetTranslation("About_Project_SourceCode");
    public string ProjectLicenseLabel => GetTranslation("About_Project_License");
    public string CreatorProfileLabel => GetTranslation("About_Project_CreatorProfile");
    public string FeedbackTitle => GetTranslation("About_Feedback_Title");
    public string FeedbackDescription => GetTranslation("About_Feedback_Description");
    public string FeedbackSafetyNote => GetTranslation("About_Feedback_SafetyNote");
    public string OpenEmailLabel => GetTranslation("About_Feedback_OpenEmail");
    public string LicensesTitle => GetTranslation("About_Licenses_Title");
    public string LicensesDescription => GetTranslation("About_Licenses_Description");

    protected override void OnLanguageChanged() =>
        RaisePropertiesChanged(
        [
            nameof(Title),
            nameof(Subtitle),
            nameof(BackLabel),
            nameof(ApplicationName),
            nameof(ProductDescription),
            nameof(VersionText),
            nameof(BuildTimeText),
            nameof(DevelopmentNotice),
            nameof(ReleaseNotesTitle),
            nameof(ReleaseVersionPickerLabel),
            nameof(ReleaseNoteSections),
            nameof(OtherPlatformTitle),
            nameof(OtherPlatformStoreLabel),
            nameof(ToggleStoreQrCodeLabel),
            nameof(StoreQrCodeLabel),
            nameof(SaveQrImageLabel),
            nameof(SecurityTitle),
            nameof(SecurityDescription),
            nameof(DatabaseProtectionDescription),
            nameof(OnlinePrivacyPolicyUri),
            nameof(OnlinePrivacyPolicyLabel),
            nameof(ProjectTitle),
            nameof(CreatorText),
            nameof(ProjectDescription),
            nameof(SourceCodeLabel),
            nameof(ProjectLicenseLabel),
            nameof(CreatorProfileLabel),
            nameof(FeedbackTitle),
            nameof(FeedbackDescription),
            nameof(FeedbackSafetyNote),
            nameof(OpenEmailLabel),
            nameof(LicensesTitle),
            nameof(LicensesDescription)
        ]);


    private void ToggleStoreQrCode()
    {
        ClearStatusMessage();
        if (_storeQrCode is null)
        {
            _storeQrCode = QrCodeBitmapEncoder.Encode(OtherPlatformStoreUri.AbsoluteUri, size: 240, margin: 4);
            this.RaisePropertyChanged(nameof(StoreQrCode));
        }

        this.RaiseAndSetIfChanged(ref _isStoreQrCodeVisible, !_isStoreQrCodeVisible, nameof(IsStoreQrCodeVisible));
        this.RaisePropertyChanged(nameof(ToggleStoreQrCodeLabel));
    }


    private async Task SaveStoreQrImageAsync()
    {
        if (GetCurrentStoreQrCode() is null)
            return;

        try
        {
            var saved = await PlatformServices.ImagePicker.SavePngAsync(
                SaveQrImageLabel, "password-manager-local-store", GetCurrentStoreQrCode, LifetimeToken);
            if (saved && GetCurrentStoreQrCode() is not null)
                ShowLocalizedSuccessMessage("QrImage_Saved");
        }
        catch (OperationCanceledException) when (LifetimeToken.IsCancellationRequested)
        {
        }
        catch
        {
            if (GetCurrentStoreQrCode() is not null)
                ShowLocalizedErrorMessage("QrImage_SaveFailed");
        }
    }


    private Bitmap? GetCurrentStoreQrCode() =>
        !IsDisposed && IsStoreQrCodeVisible ? StoreQrCode : null;


    protected override void DisposeManaged()
    {
        _storeQrCode?.Dispose();
        base.DisposeManaged();
    }
}
