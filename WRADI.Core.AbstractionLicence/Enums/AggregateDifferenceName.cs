namespace WRADI.Core.AbstractionLicence.Enums;

public enum AggregateDifferenceName
{
    Unknown = 0,
    NoOutgoingVersionOfAggregate = 1,
    DifferentLinkedLicences = 2,
    CombinedTotalDifferent = 3,
    IsSuperset = 4,
    DifferentOrderOnly = 5,
    DifferentAggregateType = 6,
    MissingLinkedLicences = 7,
    AdditionalLinkedLicences = 8,
    SingleLinkedLicenceIsDifferent = 9,
    MissingLimits = 10,
    AdditionalLimits = 11,
    LimitHasDifferentValue = 12,
    PointsAreDifferent = 13,
    PurposesAreDifferent = 14,
    TimeCutoffIsDifferent = 15,
    TimePeriodIsDifferent = 16,
    NoIncomingVersionOfAggregateNotAllLicencesAvailable = 17,
    NoIncomingVersionOfAggregate = 18,
    AsIssued = 19,
    IsNewer = 20,
    IsOlder = 21,
    MissingIssuedDate = 22,
}