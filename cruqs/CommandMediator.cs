using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace cruqs
{
    public interface ICommandMediator
    {
        Task<ICommandResult> Execute(ICommand command);
        Task<Dictionary<Guid,ICommandResult>> Execute(IEnumerable<ICommand> commands, bool continueOnFailure = false);
    }

    public class CommandMediator : ICommandMediator
    {
        protected IAggregateInstanceProvider _aggregateInstanceProvider;
        protected IFactRepository _factRepository;

        public CommandMediator(IAggregateInstanceProvider aggregateInstanceProvider, IFactRepository factRepository)
        {
            _aggregateInstanceProvider = aggregateInstanceProvider;
            _factRepository = factRepository;
        }

        public async Task<ICommandResult> Execute(ICommand command)
        {
            var aggregateRoot = await _aggregateInstanceProvider.GetAggregateRoot(aggregateRootId: command.AggregateRootId, flatModelType: new Lazy<Type>(() =>
            {
                return command.GetType().GetInterfaces().FirstOrDefault(t => t.GetGenericTypeDefinition() == typeof(ICommand<>))?.GetGenericArguments()[0];
            }));

            ICommandResult commandResult = null;
            try
            {
                commandResult = await aggregateRoot.Handle(command);
            }
            finally
            {
                if (commandResult != null && commandResult.Status != ResultStatus.Failure && command.ShouldPersist)
                {
                    aggregateRoot.UnprocessedFacts.AddRange(commandResult.FactsGenerated);
                    try
                    {
                        await _factRepository.Persist(commandResult.FactsGenerated);
                    }
                    catch(Exception ex)
                    {
                        await aggregateRoot.UndoFacts(commandResult.FactsGenerated);
                        throw;
                    }
                    
                    aggregateRoot.PersistedFacts.AddRange(aggregateRoot.UnprocessedFacts);
                    aggregateRoot.UnprocessedFacts.Clear();

                    await aggregateRoot.ApplyFacts(aggregateRoot.PersistedFacts, toPersistedState: true);
                }
                else if (commandResult != null && commandResult.FactsGenerated != null && commandResult.FactsGenerated.Any())
                {
                    await aggregateRoot.UndoFacts(commandResult.FactsGenerated);
                }
            }
            return commandResult;
        }

        public Task<Dictionary<Guid, ICommandResult>> Execute(IEnumerable<ICommand> commands, bool continueOnFailure = false)
        {
            // Bulk load AggregateRoot Persisted Facts
            // GetAggregateRoot
            // Handle Each Command
            // If Command is Successful, continue to next command otherwise only continue if continueOnFailure is true
            // Once all commands have been handled, write generated facts to the PersistedFactsRepository
            // Update PersistedState on AggregateRoots
            // Publish Facts
            // Return CommandResults
            throw new NotImplementedException();
        }
    }
}
