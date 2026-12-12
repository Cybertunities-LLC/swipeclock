public sealed record CloudObjectWriteResult(
    string ObjectName,
    long Generation,
    bool Created);
