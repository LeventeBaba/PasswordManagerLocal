using ReactiveUI;
using PasswordManagerLocal.Common.Core.Responses.Vault;

namespace PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Passwords;

public sealed class CustomColorItemViewModel : MultiSelectableListItemViewModel
{
    private string _deleteLabel;

    private CustomColorItemViewModel(
        CustomUserColorInfoResponse color,
        string deleteLabel,
        PasswordsViewModel owner)
    {
        Owner = owner;
        Id = color.Id;
        Name = color.ColorName;
        ColorCode = PasswordColorUtility.NormalizeKnownColor(color.ColorCode);
        _deleteLabel = deleteLabel;

    }

    public PasswordsViewModel Owner { get; }

    public override bool IsSelectionModeActive => Owner.IsCustomColorMultiSelectionActive;

    public Guid Id { get; }

    public string? Name { get; }

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? ColorCode : Name;

    public string ColorCode { get; }

    public string DeleteLabel
    {
        get => _deleteLabel;
        private set => this.RaiseAndSetIfChanged(ref _deleteLabel, value);
    }

    public void ApplyDeleteLabel(string deleteLabel) => DeleteLabel = deleteLabel;


    public static CustomColorItemViewModel Create(
        CustomUserColorInfoResponse color,
        string deleteLabel,
        PasswordsViewModel owner) =>
        new(color, deleteLabel, owner);
}
