using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;

namespace cruqs
{
    public interface ICommandMediator
    {
        Task<Dictionary<Guid, ICommandResult>> Execute(
            IEnumerable<ICommand> commands,
            bool continueOnFailure = false,
            CancellationToken cancellationToken = default);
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

        public async Task<Dictionary<Guid, ICommandResult>> Execute(
            IEnumerable<ICommand> commands,
            bool continueOnFailure = false,
            CancellationToken cancellationToken = default)
        {
            var commandList = commands as IList<ICommand> ?? commands.ToList();
            var aggregateRootIds = commandList.Select(c => c.AggregateRootId).Distinct().ToList();
            await _aggregateInstanceProvider.LockAggregateRoots(aggregateRootIds);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _aggregateInstanceProvider.LoadAggregateRootFacts(aggregateRootIds);
                ICommand currentCommand = null;
                var commandResults = new Dictionary<Guid, ICommandResult>();
                var errorEncountered = false;
                try
                {
                    foreach (var command in commandList)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        currentCommand = command;
                        var aggregateRoot = await _aggregateInstanceProvider.GetAggregateRoot(aggregateRootId: command.AggregateRootId, flatModelType: new Lazy<Type>(() =>
                        {
                            return command.GetType().GetInterfaces().Where(t => t.IsGenericType).FirstOrDefault(t => t.GetGenericTypeDefinition() == typeof(ICommand<>))?.GetGenericArguments()[0];
                        }));

                        var commandResult = await aggregateRoot.Handle(command);
                        commandResults[command.CommandId] = commandResult;

                        if (!command.ShouldPersist)
                        {
                            await aggregateRoot.UndoFacts(commandResult.FactsGenerated);
                            continue;
                        }

                        if (commandResult.Status == ResultStatus.Failure && !continueOnFailure)
                        {
                            errorEncountered = true;
                            break;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    errorEncountered = true;
                    if (currentCommand != null)
                    {
                        commandResults[currentCommand.CommandId] = new CommandResult(currentCommand.CommandId);
                        commandResults[currentCommand.CommandId].AddError(CommandError.Cancelled());
                    }
                    throw;
                }
                catch (Exception ex)
                {
                    errorEncountered = true;
                    var result = new CommandResult(currentCommand.CommandId);
                    if (ex is InvalidOperationException ioe && ioe.Message.Contains("FK violation"))
                        result.AddError(CommandError.FkViolation(ioe.Message));
                    else
                        result.AddError(CommandError.Unhandled(ex));
                    commandResults[currentCommand.CommandId] = result;
                }
                finally
                {
                    if (!errorEncountered)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var factsToPersist = _aggregateInstanceProvider.GetInstantiatedAggregateRoots().SelectMany(ar =>
                        {
                            return ar.UnprocessedFacts;
                        });
                        try
                        {
                            await _factRepository.Persist(factsToPersist);
                        }
                        catch (Exception ex)
                        {
                            foreach (var ar in _aggregateInstanceProvider.GetInstantiatedAggregateRoots())
                            {
                                await ar.UndoFacts(ar.UnprocessedFacts);
                            }
                            foreach (var commandResult in commandResults)
                            {
                                commandResult.Value.AddError(CommandError.Persistence("Failed persisting to DB: " + ex.Message));
                            }
                        }

                        foreach (var ar in _aggregateInstanceProvider.GetInstantiatedAggregateRoots())
                        {
                            ar.PersistedFacts.AddRange(ar.UnprocessedFacts);
                            ar.UnprocessedFacts.Clear();

                            await ar.ApplyFacts(ar.PersistedFacts, toPersistedState: true);
                        }
                    }
                    else
                    {
                        foreach (var ar in _aggregateInstanceProvider.GetInstantiatedAggregateRoots())
                        {
                            await ar.UndoFacts(ar.UnprocessedFacts);
                        }
                    }
                }
                return commandResults;
            }
            finally
            {
                await _aggregateInstanceProvider.UnLockAggregateRoots(aggregateRootIds);
            }
        }
    }
}
