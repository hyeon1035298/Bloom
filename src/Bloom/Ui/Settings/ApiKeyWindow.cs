using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > AI 계정's key entry for one API provider, on the same surface as ConfirmWindow: a masked field (the key is never
/// shown, not even while typed), a link to the provider's key page, 저장 · 취소. Enter saves, Esc cancels.
internal sealed class ApiKeyWindow : SheetWindow
{
    private readonly PasswordBox field;
    private string? result;

    private ApiKeyWindow(Window? owner, ApiProvider provider)
        : base(owner, Tr($"{provider.Name} API 키", $"{provider.Name} API Key"),
            Tr($"키는 이 PC에만 암호화하여 저장하며 {provider.Name}에 보내는 요청에만 사용합니다. 사용 요금은 {provider.Name} 계정에 청구됩니다.",
            $"Your key is encrypted and stored only on this PC, and used only for requests to {provider.Name}. Usage is billed to your {provider.Name} account."))
    {
        field = new PasswordBox();
        var link = TutorialParts.Link(Tr("키 발급 페이지 열기", "Open Key Page"), () => Launch.Open(provider.KeyPage), 14);
        link.Margin = new Thickness(0, 8, 0, 0);
        Body.Children.Add(link);
        Body.Children.Add(TypedField.Make(field));
        SaveActions(Save);
        Loaded += (_, _) => field.Focus();
    }

    private void Save()
    {
        if (field.Password.Trim().Length == 0) return;
        result = field.Password.Trim();
        Close();
    }

    /// QA: the window as it opens.
    internal static ApiKeyWindow ForQa(ApiProvider provider) => new(null, provider);

    /// Asks for the provider's key; null when cancelled.
    public static string? Ask(Window? owner, ApiProvider provider)
    {
        var w = new ApiKeyWindow(owner, provider);
        w.ShowDialog();
        return w.result;
    }
}
