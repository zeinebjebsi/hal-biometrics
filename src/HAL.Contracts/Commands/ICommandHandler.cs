using System.Threading;
using System.Threading.Tasks;
using HAL.Kernel.Results;

namespace HAL.Contracts.Commands
{
    /// <summary>
    /// Handler for executing commands on devices.
    /// </summary>
    /// <typeparam name="TCommand">The command type to handle.</typeparam>
    /// <typeparam name="TResult">The result type.</typeparam>
    public interface ICommandHandler<in TCommand, TResult> where TCommand : ICommand
    {
        /// <summary>
        /// Handles the command execution on a device.
        /// </summary>
        /// <param name="device">The device adapter to execute on.</param>
        /// <param name="command">The command to execute.</param>
        /// <param name="ct">Cancellation token.</param>
        Task<OperationResult<TResult>> HandleAsync(IDeviceAdapter device, TCommand command, CancellationToken ct = default);
    }

    /// <summary>
    /// Handler for commands that don't return a value.
    /// </summary>
    /// <typeparam name="TCommand">The command type to handle.</typeparam>
    public interface ICommandHandler<in TCommand> where TCommand : ICommand
    {
        /// <summary>
        /// Handles the command execution on a device.
        /// </summary>
        Task<OperationResult> HandleAsync(IDeviceAdapter device, TCommand command, CancellationToken ct = default);
    }
}
