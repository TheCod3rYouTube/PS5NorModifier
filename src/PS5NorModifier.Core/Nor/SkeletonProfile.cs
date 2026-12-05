using System.Text.Json.Serialization;

namespace PS5NorModifier.Core.Nor;

/// <summary>A byte range copied from the console's old dump into the new NOR.</summary>
public sealed record NorRegion
{
    public string Name { get; init; } = "";
    [JsonConverter(typeof(HexLongConverter))]
    public long Offset { get; init; }
    public int Length { get; init; }
}

/// <summary>
/// A clean "skeleton" NOR for one family of boards. The skeleton .bin itself is supplied by the user
/// (it is console firmware and is not shipped with the app).
/// </summary>
public sealed record SkeletonProfile
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Model numbers this skeleton is meant for, e.g. "CFI-10xx".</summary>
    public string Models { get; init; } = "";
    /// <summary>File name looked up in the skeletons folder, or an absolute path.</summary>
    public required string SkeletonFile { get; init; }
    /// <summary>Id of the <see cref="NorLayout"/> that describes this board.</summary>
    public string LayoutId { get; init; } = NorLayout.Standard.Id;
    public ConsoleEdition DefaultEdition { get; init; } = ConsoleEdition.Disc;
    /// <summary>The console family the skeleton must be. Unknown skips the check.</summary>
    public ConsoleFamily Family { get; init; } = ConsoleFamily.Unknown;
    /// <summary>Extra regions to copy from the old dump, such as console-specific data blocks.</summary>
    public List<NorRegion> TransplantRegions { get; init; } = [];

    /// <summary>Profiles for every board. Each has a skeleton bundled with the app (see <see cref="SkeletonLibrary"/>).</summary>
    public static IReadOnlyList<SkeletonProfile> BuiltIn { get; } =
    [
        new() { Id = "ps5-10xx", Name = "PS5 10xx", Models = "CFI-10xx", SkeletonFile = "PS5_10xx.bin", Family = ConsoleFamily.Original },
        new() { Id = "ps5-11xx", Name = "PS5 11xx", Models = "CFI-11xx", SkeletonFile = "PS5_11xx.bin", Family = ConsoleFamily.Original },
        new() { Id = "ps5-12xx", Name = "PS5 12xx", Models = "CFI-12xx", SkeletonFile = "PS5_12xx.bin", Family = ConsoleFamily.Original },
        new() { Id = "ps5-slim-20xx", Name = "PS5 Slim 20xx", Models = "CFI-20xx", SkeletonFile = "PS5_Slim_20xx.bin", Family = ConsoleFamily.Slim },
        new() { Id = "ps5-slim-21xx", Name = "PS5 Slim 21xx", Models = "CFI-21xx", SkeletonFile = "PS5_Slim_21xx.bin", Family = ConsoleFamily.Slim },
        new() { Id = "ps5-pro", Name = "PS5 Pro", Models = "CFI-70xx", SkeletonFile = "PS5_Pro.bin", Family = ConsoleFamily.Pro, DefaultEdition = ConsoleEdition.Digital },
    ];
}

public sealed record SkeletonBuildRequest
{
    public required SkeletonProfile Profile { get; init; }
    public required NorLayout Layout { get; init; }
    public required string SkeletonPath { get; init; }
    /// <summary>The console's old dump. Its identity values and transplant regions are copied when present.</summary>
    public NorFile? Donor { get; init; }
    /// <summary>Values entered by hand. These win over values from the donor.</summary>
    public NorEdits Manual { get; init; } = new();
    public bool CopyTransplantRegions { get; init; } = true;
}

public sealed record SkeletonBuildResult(NorFile Nor, IReadOnlyList<string> Log, IReadOnlyList<string> Warnings);

public static class SkeletonBuilder
{
    public static SkeletonBuildResult Build(SkeletonBuildRequest req)
    {
        if (!File.Exists(req.SkeletonPath))
            throw new FileNotFoundException($"Skeleton file not found: {req.SkeletonPath}. Put your {req.Profile.Name} skeleton in the skeletons folder or choose it manually.", req.SkeletonPath);

        var skeletonCheck = NorValidator.ValidateFile(req.SkeletonPath, req.Layout);
        if (!skeletonCheck.IsValid)
            throw new InvalidDataException($"The skeleton isn't a valid PS5 NOR: {skeletonCheck.Summary}");
        if (req.Donor is not null && NorValidator.Validate(req.Donor) is { IsValid: false } donorCheck)
            throw new InvalidDataException($"The old dump isn't a valid PS5 NOR: {donorCheck.Summary}");

        var nor = NorFile.Load(req.SkeletonPath, req.Layout);
        var log = new List<string> { $"Loaded skeleton {Path.GetFileName(req.SkeletonPath)} ({nor.Size:N0} bytes) using layout '{req.Layout.Name}'." };
        var warnings = new List<string>(skeletonCheck.Warnings);

        var skeletonFamily = nor.ReadFlag().Family;
        if (req.Profile.Family != ConsoleFamily.Unknown && skeletonFamily != ConsoleFamily.Unknown && skeletonFamily != req.Profile.Family)
            throw new InvalidDataException($"This skeleton is a {skeletonFamily.DisplayName()} NOR, not a {req.Profile.Family.DisplayName()} one. Choose the {req.Profile.Name} skeleton.");

        if (!req.Layout.Verified)
            warnings.Add($"The '{req.Layout.Name}' layout is not verified. Load the result and check every value before flashing.");

        NorInfo? donorInfo = null;
        if (req.Donor is not null)
        {
            var donor = req.Donor.Layout.Id == req.Layout.Id ? req.Donor : req.Donor.WithLayout(req.Layout);
            donorInfo = donor.ReadInfo();
            if (donor.Size != nor.Size)
                warnings.Add($"Old dump is {donor.Size:N0} bytes but the skeleton is {nor.Size:N0} bytes. Are they for the same board?");
            log.Add($"Taking values from old dump {Path.GetFileName(req.Donor.SourcePath ?? "(memory)")}.");
            if (ConsoleEditions.IncompatibilityReason(skeletonFamily, donorInfo.Family) is { } reason)
                throw new InvalidDataException($"The old dump is from a {donorInfo.Family.DisplayName()}, but the skeleton is a {skeletonFamily.DisplayName()} NOR. {reason}");

            if (req.CopyTransplantRegions)
            {
                foreach (var r in req.Profile.TransplantRegions)
                {
                    nor.CopyRegionFrom(donor, r.Offset, r.Length);
                    log.Add($"Copied region '{r.Name}' 0x{r.Offset:X} (+0x{r.Length:X}) from old dump.");
                }
            }
        }

        static string? Pick(string? manual, string? donor) =>
            !string.IsNullOrWhiteSpace(manual) ? manual : !string.IsNullOrWhiteSpace(donor) ? donor : null;

        var edits = new NorEdits
        {
            Edition = req.Manual.Edition ?? (donorInfo?.Edition is { } e && e != ConsoleEdition.Unknown ? e : req.Profile.DefaultEdition),
            ConsoleSerial = Pick(req.Manual.ConsoleSerial, donorInfo?.ConsoleSerial),
            MotherboardSerial = Pick(req.Manual.MotherboardSerial, donorInfo?.MotherboardSerial),
            Model = Pick(req.Manual.Model, donorInfo?.Model),
            WifiMac = Pick(req.Manual.WifiMac, donorInfo?.WifiMac),
            LanMac = Pick(req.Manual.LanMac, donorInfo?.LanMac),
        };

        var discOriginal = skeletonFamily == ConsoleFamily.Original && edits.Edition == ConsoleEdition.Disc;
        if (discOriginal)
        {
            if (edits.ConsoleSerial is null || edits.MotherboardSerial is null)
                warnings.Add("A serial was not given, so the skeleton's value is kept. On a disc edition the serials must match the console's disc drive.");
            warnings.Add(DiscDriveNote(ConsoleEdition.Disc));
        }
        else if (skeletonFamily == ConsoleFamily.Original && edits.Edition == ConsoleEdition.Digital)
        {
            warnings.Add(DiscDriveNote(ConsoleEdition.Digital));
        }
        if (edits.WifiMac is null || edits.LanMac is null) warnings.Add("A MAC address was not given; the skeleton's value is kept.");

        log.AddRange(nor.Apply(edits));

        var built = nor.ReadInfo();
        if (string.IsNullOrWhiteSpace(built.ConsoleSerial) || string.IsNullOrWhiteSpace(built.MotherboardSerial))
            throw new InvalidDataException(
                $"The new NOR would have no {(string.IsNullOrWhiteSpace(built.ConsoleSerial) ? "console" : "motherboard")} serial. " +
                $"Enter one or load the console's old dump. {NorFile.SerialRequiredReason}");
        return new SkeletonBuildResult(nor, log, warnings);
    }

    /// <summary>What the edition means for the disc drive on an original (10xx–12xx) console.</summary>
    public static string DiscDriveNote(ConsoleEdition edition) => edition == ConsoleEdition.Digital
        ? "Digital edition NOR: the disc drive won't work, even if one is fitted."
        : "Disc edition NOR: the console's disc drive must be the one that matches these serials. With a different drive, " +
          "discs won't load and updates end in a safe mode loop (error SU-101312).";
}
