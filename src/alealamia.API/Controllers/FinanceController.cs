using alealamia.API.Helpers.Extensions;
using alealamia.Application.DTOs.FinanceLedger;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers;

/// <summary>A freelancer's own earnings, deductions and balance.</summary>
[ApiController]
[Route("api/finance")]
[Authorize(Roles = AppRoles.Freelancer)]
public class FinanceController : ControllerBase
{
    private readonly IFreelancerFinanceService _finance;
    private readonly IFreelancerProfileService _freelancerProfiles;

    public FinanceController(IFreelancerFinanceService finance, IFreelancerProfileService freelancerProfiles)
    {
        _finance = finance;
        _freelancerProfiles = freelancerProfiles;
    }

    [HttpGet("summary")]
    public async Task<ActionResult<FreelancerFinanceSummaryDto>> GetSummary()
    {
        var me = await _freelancerProfiles.GetApprovedFreelancerAsync(User);
        return Ok(await _finance.GetFinanceSummaryAsync(me.Id));
    }

    [HttpGet("ledger")]
    public async Task<ActionResult<IEnumerable<FreelancerLedgerEntryDto>>> GetLedger()
    {
        var me = await _freelancerProfiles.GetApprovedFreelancerAsync(User);
        return Ok((await _finance.GetLedgerByFreelancerProfileIdAsync(me.Id)).OrderByDescending(e => e.CreatedAt));
    }
}

/// <summary>The admin's view of the ledger. Earnings are recorded when a delivery is approved, never by hand.</summary>
[ApiController]
[Route("api/admin/finance")]
[Authorize(Roles = AppRoles.Admin)]
public class AdminFinanceController : ControllerBase
{
    private readonly IFreelancerFinanceService _finance;

    public AdminFinanceController(IFreelancerFinanceService finance)
    {
        _finance = finance;
    }

    [HttpGet("freelancers/{freelancerProfileId:int}/summary")]
    public async Task<ActionResult<FreelancerFinanceSummaryDto>> GetSummary(int freelancerProfileId)
        => Ok(await _finance.GetFinanceSummaryAsync(freelancerProfileId));

    [HttpGet("freelancers/{freelancerProfileId:int}/ledger")]
    public async Task<ActionResult<IEnumerable<FreelancerLedgerEntryDto>>> GetLedger(int freelancerProfileId)
        => Ok((await _finance.GetLedgerByFreelancerProfileIdAsync(freelancerProfileId)).OrderByDescending(e => e.CreatedAt));

    [HttpGet("tasks/{taskId:int}/ledger")]
    public async Task<ActionResult<IEnumerable<FreelancerLedgerEntryDto>>> GetByTask(int taskId)
        => Ok(await _finance.GetLedgerByTaskIdAsync(taskId));
}
