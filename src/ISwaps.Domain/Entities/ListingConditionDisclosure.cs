using ISwaps.Domain.Enums;

namespace ISwaps.Domain.Entities;

public sealed record ListingFault(DeviceIssueCategory Category, string? Notes);

public sealed record ListingRepair(DeviceIssueCategory Component, string? Notes);

public sealed record ListingConditionDisclosure(
    FaultDisclosureStatus FaultStatus,
    IReadOnlyList<ListingFault> Faults,
    RepairHistoryStatus RepairHistoryStatus,
    IReadOnlyList<ListingRepair> Repairs,
    IReadOnlyList<IncludedAccessory> IncludedAccessories,
    string? OtherAccessoryNotes)
{
    public static ListingConditionDisclosure Unknown { get; } = new(
        FaultDisclosureStatus.NotFullyChecked,
        [],
        RepairHistoryStatus.Unknown,
        [],
        [],
        null);
}
