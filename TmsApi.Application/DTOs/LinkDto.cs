namespace TmsApi.Application.DTOs;

// ✅ Reason: Represents a hypermedia link (HATEOAS).
public record LinkDto(string Href, string Rel, string Method);
