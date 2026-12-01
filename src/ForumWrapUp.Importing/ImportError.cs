using FluentResults;

namespace ForumWrapUp.Importing;

public sealed class ImportError : Error
{
    public ImportError(ImportErrorCode code, string message) : base(message)
    {
        Code = code;
    }

    public ImportErrorCode Code { get; }
}
