using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MediGuard.Models.ViewModels;

namespace MediGuard.Services
{
    public interface IMediPlusB2BService
    {
        Task<(bool Success, string Message, Guid? OrderId)> CreateB2BOrderAsync(B2BOrderViewModel model);

        /// <summary>
        /// REST/ERP entry point: lines carry only MedicineId + Quantity, so supplier batches
        /// are allocated server-side in FEFO (earliest-expiry-first) order. Optionally writes
        /// a Payment ledger row for the order.
        /// </summary>
        Task<(bool Success, string Message, Guid? OrderId, string? OrderNumber)> CreateB2BOrderFromMedicinesAsync(
            Guid purchaserPharmacyId,
            Guid supplierPharmacyId,
            IReadOnlyList<(Guid MedicineId, int Quantity)> lines,
            string shippingAddress,
            string? notes,
            bool createPaymentLedgerEntry);
    }
}