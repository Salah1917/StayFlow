using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Media.Domain;

public sealed class ImageVariant : Entity<Guid>
{
    private ImageVariant()
    {
    }

    private ImageVariant(Guid id, Guid imageAssetId, string label, int width, int height, string objectKey)
        : base(id)
    {
        ImageAssetId = imageAssetId;
        Label = label;
        Width = width;
        Height = height;
        ObjectKey = objectKey;
    }

    public Guid ImageAssetId { get; private set; }
    public string Label { get; private set; } = null!;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public string ObjectKey { get; private set; } = null!;

    public static ImageVariant Create(
        Guid imageAssetId,
        string label,
        int width,
        int height,
        string objectKey) =>
        new(Guid.NewGuid(), imageAssetId, label, width, height, objectKey);
}
