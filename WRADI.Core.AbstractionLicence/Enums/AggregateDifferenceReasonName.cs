namespace WRADI.Core.AbstractionLicence.Enums;

public enum AggregateDifferenceReasonName
{
    Unknown = 0,
    NoLinkBackFromLicencePerspective = 1,
    DifferentLinkedLicences = 2,
    CombinedTotalDifferent = 3,
    IsSuperset = 4,
    DifferentOrderOnly = 5,
    DifferentAggregateTypes = 6
}