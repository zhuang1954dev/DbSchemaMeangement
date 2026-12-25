using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using DbSchemaManager.Application.Connections;
using DbSchemaManager.Application.Settings;
using DbSchemaManager.Application.Sql;
using DbSchemaManager.Domain.Compare;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>可以執行更新的連線；<see cref="ConfirmName"/> 是確認時要輸入的文字。</summary>
public sealed record ExecuteTarget(string Label, string ConfirmName, ConnectionSettings Connection);

/// <summary>「執行更新」視窗：選連線、輸入密碼與連線名稱確認後才能執行。</summary>
public sealed partial class ExecuteDialogViewModel : ObservableObject
{
    private readonly CollectionSqlService _service;
    private readonly PasswordCache _passwords;

    public ExecuteDialogViewModel(
        IReadOnlyList<ExecuteTarget> targets, ExecuteTarget? preselect, CollectionSqlService service,
        CollectionSql sql, PasswordCache passwords)
    {
        _service = service;
        _passwords = passwords;
        Targets = targets;
        Sql = sql;
        _selectedTarget = preselect ?? targets.FirstOrDefault();
        PasswordField = new PasswordFieldViewModel(passwords,
            () => SelectedTarget is { } t ? new PasswordTarget(t.ConfirmName, t.Connection.Id) : null);
        PasswordField.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanExecute));
        PasswordField.Refresh();
    }

    public IReadOnlyList<ExecuteTarget> Targets { get; }

    public bool HasTargets => Targets.Count > 0;

    public string NoTargetText => $"沒有可以執行的 {DatabaseKindOption.LabelOf(Sql.Kind)} 連線，請先到「資料庫連線」新增，或在第一步手動輸入連線。";

    public CollectionSql Sql { get; }

    [ObservableProperty] private ExecuteTarget? _selectedTarget;
    [ObservableProperty] private string _confirmText = "";

    public PasswordFieldViewModel PasswordField { get; }

    public int StatementCount => Sql.Statements.Count;

    public int DropCount => Sql.AutoItems.Count(i => i.Difference.Kind == DifferenceKind.Removed);

    public string DescriptionHead => $"依清單順序執行 {StatementCount} 條語句";

    public string DropText => DropCount > 0 ? $"，其中 {DropCount} 條 DROP" : "";

    public string DescriptionTail => Sql.ManualItems.Count > 0 ? $"。需手動處理的 {Sql.ManualItems.Count} 個項目不會執行。" : "。";

    /// <summary>連線名稱含 production（不分大小寫）時提醒是正式環境。</summary>
    public bool IsProduction => SelectedTarget is { } t && Production().IsMatch(t.Label);

    public bool UsesTransaction => _service.UsesTransaction(Sql.Kind);

    public bool UsesRestore => !UsesTransaction;

    /// <summary>以交易執行、但清單含有不能在交易中執行的項目：不能執行。</summary>
    public bool IsBlocked => UsesTransaction && Sql.NonTransactionalItems.Count > 0;

    public bool ShowTransactionNotice => UsesTransaction && !IsBlocked;

    public string BlockedText =>
        $"清單含有不能在交易中執行的項目：{string.Join("、", Sql.NonTransactionalItems.Select(i => CollectionSql.Label(i.Difference)))}。請移出清單後再執行。";

    public string RestorePreview => Sql.RestoreText(RestoreScript.Preview(Sql.Statements)).TrimEnd();

    public bool CanConfirm => SelectedTarget is not null && !IsBlocked;

    public bool CanExecute => CanConfirm
        && (PasswordField.IsRemembered || PasswordField.Text.Length > 0)
        && ConfirmText.Trim() == SelectedTarget!.ConfirmName;

    /// <summary>執行時使用的密碼：記住的密碼，或這次輸入的密碼。</summary>
    public string EffectivePassword =>
        SelectedTarget is { } t && _passwords.TryGet(t.Connection.Id, out var saved) ? saved : PasswordField.Text;

    partial void OnSelectedTargetChanged(ExecuteTarget? value)
    {
        ConfirmText = "";
        PasswordField.Reset();
        OnPropertyChanged(nameof(IsProduction));
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(CanExecute));
    }

    partial void OnConfirmTextChanged(string value) => OnPropertyChanged(nameof(CanExecute));

    [GeneratedRegex("production", RegexOptions.IgnoreCase)]
    private static partial Regex Production();
}
