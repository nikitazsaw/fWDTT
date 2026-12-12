namespace Fwdtt.Core;

public static class TransportFailure
{
    public static string Describe(string message, string mode, bool otherVpn) =>
        otherVpn && mode is "auto" or "socks5" or "http"
            ? message + " Также обнаружен другой VPN: его ограничения могут мешать прокси. Проверьте исключения FWDTT в этом VPN или повторите без него."
            : message;
}
