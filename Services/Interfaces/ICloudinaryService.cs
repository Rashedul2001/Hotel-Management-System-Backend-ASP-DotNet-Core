namespace Hotel_Management_System_Backend_dotNet.Services.Interfaces;

public interface ICloudinaryService
{
    Task<CloudinaryUploadResult> UploadProfilePictureAsync(
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<CloudinaryUploadResult> UploadRoomImageAsync(
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<CloudinaryUploadResult> UploadHeroImageAsync(
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<CloudinaryUploadResult> UploadOfferImageAsync(
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default);

    Task<CloudinaryUploadResult> UploadGalleryImageAsync(
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default);

    Task DeleteImageAsync(
        string publicId,
        CancellationToken cancellationToken = default);
}

public sealed record CloudinaryUploadResult(
    string SecureUrl,
    string PublicId);