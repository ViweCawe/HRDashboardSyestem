using System.Security.Cryptography;
using System.Text;
using ClassLibrary.ImportAndStaging.Data;
using ClassLibrary.ImportAndStaging.Models;

namespace ClassLibrary.ImportAndStaging.Services;

public sealed class HoursImportService(HoursCsvReader reader, IHoursImportRepository imports)
{
    public const int MaxFileSize = 5 * 1024 * 1024;

    public async Task<ImportBatch> StageAsync(Stream stream, string fileName, HoursImportOptions options, string actor,
        string delimiter = ",", CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);
        options.Validate();
        fileName = Path.GetFileName(fileName.Replace('\\', '/'));
        if (!Path.GetExtension(fileName).Equals(".csv", StringComparison.OrdinalIgnoreCase) || fileName.Length > 260)
        {
            throw new InvalidDataException("Choose a UTF-8 CSV with a filename no longer than 260 characters.");
        }

        using var buffer = new MemoryStream();
        var block = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(block, cancellationToken)) > 0)
        {
            if (buffer.Length + count > MaxFileSize)
            {
                throw new InvalidDataException("The hours CSV exceeds 5 MB.");
            }

            await buffer.WriteAsync(block.AsMemory(0, count), cancellationToken);
        }

        var bytes = buffer.ToArray();
        string contents;
        try
        {
            contents = new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Save the hours CSV as UTF-8 before uploading.", exception);
        }

        var preview = reader.Read(contents, options, delimiter);
        return await imports.StageAsync(fileName, Convert.ToHexString(SHA256.HashData(bytes)), options,
            actor, preview, cancellationToken);
    }
}
