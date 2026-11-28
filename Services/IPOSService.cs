using System.Threading.Tasks;
using MediGuard.Models;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    /// <summary>
    /// Walk-in over-the-counter sales for the Manager-run POS counter.
    /// </summary>
    public interface IPOSService
    {
        /// <summary>
        /// Processes a walk-in POS sale end to end inside one database transaction:
        /// creates the order, deducts stock FEFO from active inventory batches,
        /// writes the order item lines and records the paid payment.
        /// </summary>
        /// <param name="model">Cart lines and payment method from the POS counter.</param>
        /// <param name="managerUserId">Id of the Manager who is operating the counter.</param>
        /// <returns>The persisted <see cref="Order"/> with its total already settled as PAID.</returns>
        Task<Order> ProcessCheckoutAsync(POSCheckoutViewModel model, string managerUserId);
    }
}
