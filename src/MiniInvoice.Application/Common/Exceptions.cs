namespace MiniInvoice.Application.Common;

/// <summary>The requested resource does not exist. Mapped to HTTP 404.</summary>
public sealed class NotFoundException(string resource, object key)
    : Exception($"{resource} '{key}' was not found.")
{
    public string Resource { get; } = resource;

    public object Key { get; } = key;
}

/// <summary>The request clashes with existing state, e.g. a duplicate unique key. Mapped to HTTP 409.</summary>
public sealed class ConflictException(string message, Exception? innerException = null)
    : Exception(message, innerException);
