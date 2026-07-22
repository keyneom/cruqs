using System;
using System.Linq;
using System.Collections.Generic;

namespace cruqs
{
    public enum ResultStatus
    {
        Success = 1,
        Warning = 2,
        Failure = 3
    }

    public interface ICommandResult
    {
        Guid CommandId { get; }
        ResultStatus Status { get; }
        IEnumerable<IFact> FactsGenerated { get; }
        List<string> Warnings { get; }
        void AddWarning(string warning);
        void AddWarnings(IEnumerable<string> warnings);
        /// <summary>Legacy string errors (message text). Prefer <see cref="StructuredErrors"/>.</summary>
        List<string> Errors { get; }
        List<CommandError> StructuredErrors { get; }
        void AddError(string error);
        void AddError(CommandError error);
        void AddErrors(IEnumerable<string> errors);
        void AddErrors(IEnumerable<CommandError> errors);
    }

    public class CommandResult : ICommandResult
    {
        public Guid CommandId { get; set; }
        public ResultStatus Status { get; set; }
        public IEnumerable<IFact> FactsGenerated { get; set; }
        public List<string> Warnings { get; set; }
        public List<string> Errors { get; set; }
        public List<CommandError> StructuredErrors { get; set; }

        public CommandResult(Guid commandId, IEnumerable<string> warnings = null, IEnumerable<string> errors = null)
        {
            CommandId = commandId;
            Warnings = warnings?.ToList() ?? new List<string>();
            Errors = new List<string>();
            StructuredErrors = new List<CommandError>();
            if (errors != null)
            {
                foreach (var e in errors) AddError(e);
            }
            Status = Errors.Any() ? ResultStatus.Failure : Warnings.Any() ? ResultStatus.Warning : ResultStatus.Success;
        }

        public void AddWarning(string warning)
        {
            Warnings.Add(warning);
            Status = Status == ResultStatus.Success ? ResultStatus.Warning : Status;
        }

        public void AddWarnings(IEnumerable<string> warnings)
        {
            Warnings.AddRange(warnings);
            Status = Status == ResultStatus.Success ? ResultStatus.Warning : Status;
        }

        public void AddError(string error)
        {
            AddError(new CommandError(CommandError.CodeUnknown, error));
        }

        public void AddError(CommandError error)
        {
            if (error == null) return;
            StructuredErrors.Add(error);
            Errors.Add(error.Message);
            Status = ResultStatus.Failure;
        }

        public void AddErrors(IEnumerable<string> errors)
        {
            if (errors == null) return;
            foreach (var e in errors) AddError(e);
        }

        public void AddErrors(IEnumerable<CommandError> errors)
        {
            if (errors == null) return;
            foreach (var e in errors) AddError(e);
        }
    }
}
