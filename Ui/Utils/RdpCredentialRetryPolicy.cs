namespace _1RM.Utils;

internal static class RdpCredentialRetryPolicy
{
    // OnLogonError: invalid credentials and STATUS_LOGON_FAILURE only.
    internal static bool IsInvalidLogon(int error) => error is 0 or unchecked((int)0xC000006D)
        or unchecked((int)0x8009030C); // SEC_E_LOGON_DENIED (CredSSP).

    internal static bool IsBlockedLogon(int error) => error is 1 or -1
        or unchecked((int)0xC000006E) or unchecked((int)0xC0000224);

    // NLA can report 2055 (SSL_ERR_LOGON_FAILURE) without firing OnLogonError
    // or supplying any GetErrorDescription text.
    // Certificate, account lockout/restriction and password-expiry failures are excluded.
    internal static bool IsCredentialDisconnect(int reason) => reason is 2055 or 2567 or 50331649 or 50331669
        or unchecked((int)0x8009030C);
}
