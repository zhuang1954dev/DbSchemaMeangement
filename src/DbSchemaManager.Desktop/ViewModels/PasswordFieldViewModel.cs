using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DbSchemaManager.Application.Connections;

namespace DbSchemaManager.Desktop.ViewModels;

/// <summary>需要密碼的連線；連線欄位還沒填完、不知道是哪個連線時，<paramref name="ConnectionId"/> 為 null。</summary>
public sealed record PasswordTarget(string Name, Guid? ConnectionId);

/// <summary>
/// 密碼欄位：還沒輸入過就顯示輸入框（帶入上次連線失敗的密碼），輸入過就顯示「✓ 已輸入」。
/// <paramref name="target"/> 取得目前選擇的連線；不需要密碼時為 null。
/// </summary>
public sealed partial class PasswordFieldViewModel(PasswordCache passwords, Func<PasswordTarget?> target) : ObservableObject
{
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private bool _showBox;
    [ObservableProperty] private bool _isRemembered;

    private string ConnectionName => target()?.Name ?? "";

    public string Label => $"{ConnectionName} 的密碼";

    public string RememberedText => $"✓ 已輸入 {ConnectionName} 的密碼（工具開著期間記住）";

    /// <summary>選擇的連線改變：清除剛才輸入的內容。</summary>
    public void Reset()
    {
        Text = "";
        Refresh();
    }

    /// <summary>依目前的連線更新顯示；輸入框仍顯示時保留剛才輸入的內容。</summary>
    public void Refresh()
    {
        var current = target();
        IsRemembered = current?.ConnectionId is { } id && passwords.TryGet(id, out _);
        ShowBox = current is not null && !IsRemembered;
        if (!ShowBox)
        {
            Text = "";
        }
        else if (Text.Length == 0 && current!.ConnectionId is { } failed)
        {
            Text = passwords.LastFailed(failed);
        }

        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(RememberedText));
    }

    /// <summary>「重新輸入」：清除記住的密碼。</summary>
    [RelayCommand]
    private void Reenter()
    {
        if (target()?.ConnectionId is { } id)
        {
            passwords.Remove(id);
        }

        Reset();
    }
}
