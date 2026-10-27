using System;
using System.Threading.Tasks;

namespace MediGuard.Services
{
    public interface IPrescriptionService
    {
        Task ApprovePrescriptionAsync(Guid prescriptionId, string currentUserId, string? note = null);
        Task RejectPrescriptionAsync(Guid prescriptionId, string reason, string? note = null, string? verifierId = null);
    }
}
