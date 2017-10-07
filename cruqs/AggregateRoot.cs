using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace cruqs
{
    public interface IAggregateRoot : IAggregate
    {
        List<IFact> PersistedFacts { get; set; }
        List<IFact> UnprocessedFacts { get; set; }

        Task<ICommandResult> Handle(ICommand command);
        Task UndoFacts(IEnumerable<IFact> factsToUndo);
    }

    public interface IAggregateRoot<TFlatModel> : IAggregateRoot, IAggregate<TFlatModel> where TFlatModel : IFlatModel { }

    public abstract class AggregateRoot<TFlatModel> : Aggregate<TFlatModel>, IAggregateRoot<TFlatModel> where TFlatModel : IFlatModel
    {
        public List<IFact> PersistedFacts { get; set; }
        public List<IFact> UnprocessedFacts { get; set; }

        public override async Task AttachToParent()
        {
            // Since we are the RootAggregate we don't need to attach to a parent
        }

        public async Task<ICommandResult> Handle(ICommand command)
        {
            var facts = await GetFacts(command);
            return await ProcessFacts(command, facts);
        }

        public Task UndoFacts(IEnumerable<IFact> factsToUndo)
        {
            // This must opperate against all nestes aggregates as well, so we need to replay everything
            UnprocessedFacts = UnprocessedFacts.Except(factsToUndo).ToList();
            var remainingFacts = PersistedFacts.Union(UnprocessedFacts);
            return ApplyFacts(remainingFacts, toPersistedState: false);
        }

        public async Task<ICommandResult> ProcessFacts(ICommand command, IEnumerable<IFact> facts)
        {
            UnprocessedFacts.AddRange(facts);
            ICommandResult result = null;

            try
            {
                await ApplyFacts(facts, toPersistedState: false);
                result = await Validate(new CommandResult(command.CommandId) {FactsGenerated = facts});
            }
            finally
            {
                if (result.Status == ResultStatus.Success)
                {
                    PersistedFacts.AddRange(UnprocessedFacts);
                    UnprocessedFacts.Clear();

                    await ApplyFacts(PersistedFacts, toPersistedState: true);
                }
                else if (facts != null && facts.Any())
                {
                    await UndoFacts(facts);
                }
            }

            return result;
        }
    }
}
