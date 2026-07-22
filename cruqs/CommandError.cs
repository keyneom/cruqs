using System;

namespace cruqs
{
    /// <summary>
    /// Structured command failure detail. <see cref="Code"/> is stable for clients;
    /// <see cref="Message"/> is human-readable.
    /// </summary>
    public sealed class CommandError
    {
        public const string CodeValidation = "validation";
        public const string CodeFkViolation = "fk_violation";
        public const string CodePersistence = "persistence";
        public const string CodeCancelled = "cancelled";
        public const string CodeUnhandled = "unhandled";
        public const string CodeUnknown = "error";

        public string Code { get; }
        public string Message { get; }
        public string Target { get; }
        public Guid? EntityId { get; }

        public CommandError(string code, string message, string target = null, Guid? entityId = null)
        {
            Code = code ?? CodeUnknown;
            Message = message ?? string.Empty;
            Target = target;
            EntityId = entityId;
        }

        public static CommandError Validation(string message, string target = null, Guid? entityId = null) =>
            new CommandError(CodeValidation, message, target, entityId);

        public static CommandError FkViolation(string message, string target = null, Guid? entityId = null) =>
            new CommandError(CodeFkViolation, message, target, entityId);

        public static CommandError Persistence(string message) =>
            new CommandError(CodePersistence, message);

        public static CommandError Cancelled(string message = "Operation was cancelled.") =>
            new CommandError(CodeCancelled, message);

        public static CommandError Unhandled(Exception ex) =>
            new CommandError(CodeUnhandled, ex?.ToString() ?? "Unknown error");

        public override string ToString()
        {
            if (!string.IsNullOrEmpty(Target))
                return $"[{Code}] {Target}: {Message}";
            return $"[{Code}] {Message}";
        }
    }
}
