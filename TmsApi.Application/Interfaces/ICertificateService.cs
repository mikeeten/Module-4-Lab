namespace TmsApi.Application.Interfaces;
using TmsApi.Application.DTOs;
using System.Threading;
using System.Threading.Tasks;
public interface ICertificateService
{
    Task<CertificateResult> IssueCertificateAsync(int studentId, string courseCode, CancellationToken ct);
}
