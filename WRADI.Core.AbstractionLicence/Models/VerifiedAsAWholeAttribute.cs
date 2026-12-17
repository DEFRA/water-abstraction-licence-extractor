namespace WRADI.Core.AbstractionLicence.Models;

/// A value a verification gives in full. When merging a verification, a property of this type
/// takes the current run's value only if the verification has none at all: its own properties
/// are not filled in one by one, since a property the verification left out (null) is one the
/// reviewer cleared, not one that did not exist when they verified.
[AttributeUsage(AttributeTargets.Class)]
public sealed class VerifiedAsAWholeAttribute : Attribute;
