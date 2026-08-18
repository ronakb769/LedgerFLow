namespace LedgerFlow.Application.Common.Exceptions;

public class TokenReuseDetectedException()
    : Exception("Refresh token reuse detected; all sessions for this user have been revoked.");
