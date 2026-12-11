using Router.Core.Protocol;

namespace Router.Core.Connection;

/// <summary>Turns an engine request into the question shown in the window.</summary>
internal static class Prompts
{
    private static readonly string[] BarePasswordPrompts = ["password:", "password", "пароль:", "пароль"];

    public static PromptRequest For(EngineRequest request) => request.Kind switch
    {
        RequestKind.Username => new(request.Kind, "Логин", null, "Логин", InputMode.Text, "Продолжить"),
        RequestKind.Trust => new(request.Kind, "Подтвердите привязку к шлюзу", request.Prompt, null, InputMode.None, "Подтвердить"),
        RequestKind.GatewayFingerprint => new(request.Kind, "Другой удостоверяющий центр", request.Prompt, "SHA-256", InputMode.Text, "Продолжить"),
        RequestKind.Secret or RequestKind.Challenge => Secret(request),
        _ => throw new ArgumentOutOfRangeException(nameof(request), request.Name, "Not a question for the user."),
    };

    private static PromptRequest Secret(EngineRequest request)
    {
        var (title, placeholder) = request.Text("factor") switch
        {
            "ambiguous_after_otp" => ("После кода Indeed пришёл запрос «password:». Тип ответа не подтверждён. Если не уверены, отмените вход.", "Ответ вручную"),
            "otp" => ("Одноразовый код", "Код"),
            "otp_retry" => ("Введите новый одноразовый код", "Код"),
            "password" => ("Рабочий пароль", "Пароль"),
            _ => FromPrompt(request.Prompt.Trim()),
        };
        return new(request.Kind, title, null, placeholder, InputMode.Secret, "Продолжить");
    }

    private static (string Title, string Placeholder) FromPrompt(string prompt)
    {
        if (BarePasswordPrompts.Contains(prompt.ToLowerInvariant()))
        {
            return ("Пароль", "Пароль");
        }

        return prompt.Length == 0 ? ("Введите ответ", "Ответ") : (prompt, "Ответ");
    }
}
