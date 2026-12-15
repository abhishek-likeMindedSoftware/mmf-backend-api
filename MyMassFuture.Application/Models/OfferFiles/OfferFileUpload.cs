namespace MyMassFuture.Application.Models.OfferFiles;

/// <summary>An uploaded offer file as the controller received it. The caller owns and disposes <see cref="Content"/>.</summary>
public sealed record OfferFileUpload(string FileName, long Length, string TermCode, Stream Content);
