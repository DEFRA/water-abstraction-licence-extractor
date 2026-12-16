using WRADI.Core.AbstractionLicence.Models;

namespace WALE.Api.Areas.Extractor.Controllers.Models;

public class LicenceFinderCreateRequest
{
    public List<LicenceFinderResult>? results { get; set; }

    public string licenceType { get; set; } = "Abstraction";
}