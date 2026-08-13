using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using TmsApi.Application.Enrollments.Commands;
using TmsApi.Application.Enrollments.Queries;
using TmsApi.Application.Hubs;   // ITmsHubClient + TmsHub
using TmsApi.Api.Hubs;          // TmsHub lives here

[ApiController]
[Route("api/v{version:apiVersion}/enrollments")]
[ApiVersion("2.0")]
public class EnrollmentsController : ControllerBase
{
    private readonly IMediator _mediator;
    private readonly IHubContext<TmsHub, ITmsHubClient> _hubContext;

   public EnrollmentsController(IMediator mediator, IHubContext<TmsHub, ITmsHubClient> hubContext)
   {
    _mediator = mediator;
    _hubContext = hubContext;
}

    [HttpPost]
    public async Task<IActionResult> Enroll(EnrollStudentCommand command, CancellationToken ct)
    {
        var result = await _mediator.Send(command, ct);

        return result.Match<IActionResult>(
            onSuccess: created =>
            {
                // 🧩 After successful enrollment, broadcast status update
                _ = _hubContext.Clients.All.ReceiveEnrollmentStatusUpdated(
                    created.EnrollmentId.ToString(), "Pending");

                return CreatedAtAction(
                    nameof(GetSchedule),
                    new { studentId = created.StudentId },
                    created);
            },
            onFailure: error =>
            {
                var status = error.Code switch
                {
                    "course_not_found" => StatusCodes.Status404NotFound,
                    "course_full" or "already_enrolled" => StatusCodes.Status409Conflict,
                    _ => StatusCodes.Status400BadRequest
                };

                return Problem(
                    statusCode: status,
                    title: "Enrollment rejected",
                    detail: error.Message,
                    type: $"https://tms.local/errors/{error.Code}");
            });
    }

    [HttpPost("{id}/approve")]
    public async Task<IActionResult> Approve(string id, CancellationToken ct)
    {
        // ✅ Your existing approval logic (update DB, etc.)

        // 🧩 After DB commit succeeds, broadcast to all connected Angular clients
        await _hubContext.Clients.All.ReceiveEnrollmentStatusUpdated(id, "Approved");

        return NoContent();
    }

    [HttpGet("{studentId}/schedule")]
    public async Task<IActionResult> GetSchedule(int studentId, CancellationToken ct)
    {
        var schedule = await _mediator.Send(new GetStudentScheduleQuery(studentId), ct);
        return Ok(schedule);
    }
}
