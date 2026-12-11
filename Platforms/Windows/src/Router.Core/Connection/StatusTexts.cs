using System.Collections.Frozen;

namespace Router.Core.Connection;

/// <summary>User-facing texts. The same wording as the macOS menu where the meaning is the same.</summary>
internal static class StatusTexts
{
    public const string Disconnected = "Отключено";
    public const string Connecting = "Подключение";
    public const string AwaitingLogin = "Ожидание входа";
    public const string OpeningTunnel = "Открытие туннеля";
    public const string Connected = "Подключено";
    public const string Stopping = "Отключение";
    public const string Error = "Ошибка";
    public const string StartError = "Ошибка запуска";

    public const string StartNote = "Проверка шлюза и ранее принятого pin Check Point.";
    public const string StartFailed = "Не удалось запустить встроенный runtime.";
    public const string ConnectedNote = "SOCKS5h доступен на 127.0.0.1:1090.";
    public const string TunnelClosed = "Туннель закрыт.";
    public const string AnswerSent = "Ответ отправлен. Ждём шлюз.";
    public const string LoginNotSaved = "Шлюз принял вход, но сохранить логин не удалось.";
    public const string SavedPasswordSent = "Пароль отправлен. Ждём ответа шлюза.";
    public const string PasswordNotSaved = "Вход подтверждён. Сохранить пароль в диспетчере учётных данных не удалось.";
    public const string PasswordForgotten = "Пароль удалён. Введите его при следующем входе.";
    public const string PasswordForgetFailed = "Автоподстановка отключена. Не удалось удалить запись из диспетчера учётных данных.";
    public const string NoSavedAccount = "Сохранённого входа нет.";
    public const string SwitchingTitle = "Переключение на Router";
    public const string SwitchingNote = "Router отключает Check Point и готовит вход.";
    public const string UnknownRequest = "Неизвестный запрос шлюза.";
    public const string MissingProfile = "Не указан профиль входа.";
    public const string BrowserUnsupported = "Вход через браузер в версии для Windows пока не поддерживается.";
    public const string AttemptEnded = "Попытка входа завершилась.";

    public static readonly FrozenDictionary<string, string> StageNotes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["gateway_dns_lookup"] = "Ищем IPv4-адрес шлюза Check Point через DNS…",
        ["gateway_dns_retry"] = "DNS не вернул адрес шлюза. Повторяем запрос автоматически…",
        ["gateway_dns_verified"] = "Адрес шлюза подтверждён. Проверяем сертификат…",
        ["gateway_anchor_verified"] = "Подлинность шлюза проверена. Подготовка входа…",
        ["gateway_capabilities"] = "Получение способов входа от проверенного шлюза…",
        ["transport_preflight"] = "Автоматический выбор способа подключения к шлюзу…",
        ["ipsec_negotiating"] = "Подготовка IPsec и проверка сертификата шлюза…",
        ["ipsec_gateway_verified"] = "Шлюз IPsec проверен. Ответьте на запросы входа.",
        ["official_handoff"] = "Проверка состояния официального Check Point…",
        ["gateway_recheck"] = "Проверяем шлюз перед входом…",
        ["gateway_verified"] = "Введите данные, которые запросит Check Point, в этом окне.",
        ["authenticated"] = "Ожидаем готовность туннеля и корпоративный DNS.",
        ["ssl_dataplane_connected"] = "TLS открыт, ожидаем готовность туннеля.",
        ["socks_starting"] = "Получены адрес и DNS. Проверяем SOCKS…",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, string> Failures = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TRUST_SOURCE_NOT_PORTED"] = "Проверка шлюза на этой системе не поддерживается. Подключение остановлено.",
        ["OFFICIAL_CLIENT_MISSING"] = "Не найден клиент Check Point Endpoint Security. Router проверяет шлюз по его настройкам: установите клиент и подключитесь им один раз.",
        ["OFFICIAL_CLIENT_AMBIGUOUS"] = "Найдено несколько установок Check Point. Router не выбирает между ними. Подключение остановлено.",
        ["OFFICIAL_SIGNATURE_INVALID"] = "Подпись клиента Check Point не прошла проверку. Подключение остановлено.",
        ["OFFICIAL_PIN_MISSING"] = "Клиент Check Point ещё не подтверждал этот шлюз. Подключитесь им один раз и примите отпечаток.",
        ["OFFICIAL_PIN_MISMATCH"] = "Отпечаток шлюза не совпадает с подтверждённым в Check Point. Вход заблокирован.",
        ["OFFICIAL_SERVICE_NOT_STARTED"] = "Служба Check Point не запущена.",
        ["INVALID_DOMAINS"] = "Список рабочих сайтов пуст или повреждён. Откройте «Рабочие сайты…» в меню Router и сохраните список.",
        ["MFA_REPEAT_STOPPED"] = "Вход остановлен. После кода снова пришёл тот же запрос. Не повторяйте ввод. Проверьте способ входа или используйте Passkey.",
        ["OFFICIAL_VPN_NOT_IDLE"] = "Отключите официальный VPN.",
        ["SOCKS_PORT_OCCUPIED"] = "Порт 1090 занят.",
        ["OFFICIAL_GUI_HANDOFF_FAILED"] = "Не удалось штатно закрыть клиент Check Point.",
        ["OFFICIAL_DISCONNECT_FAILED"] = "Официальный VPN не подтвердил отключение. Повторите переключение.",
        ["TimeoutError"] = "Шлюз не ответил вовремя. Возможности входа не проверены.",
        ["ConnectionRefusedError"] = "Шлюз недоступен. Возможности входа не проверены.",
        ["SSL_SESSION_REFUSED"] = "После авторизации шлюз закрыл SSL-сеанс до готовности SOCKS.",
        ["SSL_HELLO_TIMEOUT"] = "Шлюз не подтвердил готовность SSL-туннеля.",
        ["IPSEC_FAILED"] = "Не удалось установить IPsec-туннель.",
        ["IPSEC_TRANSPORT_LOST"] = "Соединение IPsec закрылось.",
        ["IPSEC_START_TIMEOUT"] = "Шлюз не подтвердил готовность IPsec вовремя.",
        ["IPSEC_CONTROL_INVALID"] = "IPsec вернул неподтверждённые данные. Подключение остановлено.",
        ["TRANSPORT_PREFLIGHT_INVALID"] = "Не удалось определить способ подключения к шлюзу.",
        ["TRANSPORT_LOST"] = "Соединение потеряно. Для восстановления войдите снова.",
        ["SSLCertVerificationError"] = "Ошибка проверки сертификата шлюза.",
        ["SAVED_SITE_OR_PIN_CHANGED"] = "Изменилась привязка к шлюзу. Вход заблокирован.",
        ["AUTHENTICATION_REJECTED"] = "Шлюз отклонил вход. Перед новой попыткой проверьте способ входа и состояние учётной записи.",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static string Failure(string code, int? serverCode)
    {
        var text = Failures.TryGetValue(code, out var known) ? known : $"Подключение закрыто ({code}).";
        return code == "SSL_SESSION_REFUSED" && serverCode is { } gateway ? $"{text} Код шлюза: {gateway}." : text;
    }

    public static string UnexpectedExit(int exitCode) => $"Сеанс неожиданно завершился (код {exitCode}).";
}
