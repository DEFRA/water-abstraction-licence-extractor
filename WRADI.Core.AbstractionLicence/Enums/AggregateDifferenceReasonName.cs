namespace WRADI.Core.AbstractionLicence.Enums;

public enum AggregateDifferenceReasonName
{
    Unknown = 0,
    NoLinkBackFromLicencePerspective = 1,
    DifferentLinkedLicences = 2,
    CombinedTotalDifferent = 3,
    IsSuperset = 4,
    DifferentOrderOnly = 5,
    DifferentAggregateType = 6,
    MissingLinkedLicences = 7,
    AdditionalLinkedLicences = 8,
    MissingLimits = 9,
    AdditionalLimits = 10,
    LimitHasDifferentValue = 11
}