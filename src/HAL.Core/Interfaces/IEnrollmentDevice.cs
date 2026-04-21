using System;
using System.Threading;
using System.Threading.Tasks;
using HAL.Core.Enums;
using HAL.Core.Results;

namespace HAL.Core.Interfaces
{
    /// <summary>
    /// Interface for devices that support biometric enrollment operations.
    /// </summary>
    public interface IEnrollmentDevice : IDevice
    {
        #region Fingerprint Enrollment

        /// <summary>
        /// Get the count of enrolled fingerprint templates on the device.
        /// </summary>
        Task<OperationResult<int>> GetFingerprintCountAsync(CancellationToken ct = default);

        /// <summary>
        /// Start fingerprint enrollment for a user.
        /// </summary>
        /// <param name="userId">The user ID to enroll</param>
        /// <param name="fingerIndex">Finger index (0-9)</param>
        Task<OperationResult> StartFingerprintEnrollAsync(string userId, int fingerIndex, CancellationToken ct = default);

        /// <summary>
        /// Cancel an ongoing enrollment operation.
        /// </summary>
        Task<OperationResult> CancelEnrollmentAsync(CancellationToken ct = default);

        /// <summary>
        /// Get fingerprint template for a user.
        /// </summary>
        Task<OperationResult<byte[]>> GetFingerprintTemplateAsync(string userId, int fingerIndex, CancellationToken ct = default);

        /// <summary>
        /// Set fingerprint template for a user.
        /// </summary>
        Task<OperationResult> SetFingerprintTemplateAsync(string userId, int fingerIndex, byte[] template, CancellationToken ct = default);

        /// <summary>
        /// Delete fingerprint template for a user.
        /// </summary>
        Task<OperationResult> DeleteFingerprintAsync(string userId, int fingerIndex, CancellationToken ct = default);

        /// <summary>
        /// Delete all fingerprint templates for a user.
        /// </summary>
        Task<OperationResult> DeleteAllFingerprintsAsync(string userId, CancellationToken ct = default);

        #endregion

        #region Face Enrollment

        /// <summary>
        /// Get the count of enrolled face templates on the device.
        /// </summary>
        Task<OperationResult<int>> GetFaceCountAsync(CancellationToken ct = default);

        /// <summary>
        /// Start face enrollment for a user.
        /// </summary>
        Task<OperationResult> StartFaceEnrollAsync(string userId, CancellationToken ct = default);

        /// <summary>
        /// Get face template for a user.
        /// </summary>
        Task<OperationResult<byte[]>> GetFaceTemplateAsync(string userId, CancellationToken ct = default);

        /// <summary>
        /// Set face template for a user.
        /// </summary>
        Task<OperationResult> SetFaceTemplateAsync(string userId, byte[] template, CancellationToken ct = default);

        /// <summary>
        /// Delete face template for a user.
        /// </summary>
        Task<OperationResult> DeleteFaceAsync(string userId, CancellationToken ct = default);

        #endregion

        #region Card Enrollment

        /// <summary>
        /// Get the card number for a user.
        /// </summary>
        Task<OperationResult<string>> GetCardNumberAsync(string userId, CancellationToken ct = default);

        /// <summary>
        /// Set the card number for a user.
        /// </summary>
        Task<OperationResult> SetCardNumberAsync(string userId, string cardNumber, CancellationToken ct = default);

        /// <summary>
        /// Delete the card for a user.
        /// </summary>
        Task<OperationResult> DeleteCardAsync(string userId, CancellationToken ct = default);

        #endregion

        #region Capture

        /// <summary>
        /// Capture an image from the device camera.
        /// </summary>
        Task<OperationResult<byte[]>> CaptureImageAsync(CancellationToken ct = default);

        #endregion

        #region Real-time Scanning

        /// <summary>
        /// Read a card from the device (waits for card swipe).
        /// </summary>
        Task<OperationResult<string>> ReadCardAsync(CancellationToken ct = default);

        /// <summary>
        /// Scan a fingerprint template from the device.
        /// </summary>
        Task<OperationResult<byte[]>> ScanFingerprintAsync(int fingerIndex, int qualityThreshold, CancellationToken ct = default);

        /// <summary>
        /// Scan a face template from the device.
        /// </summary>
        Task<OperationResult<byte[]>> ScanFaceAsync(CancellationToken ct = default);

        #endregion
    }
}
