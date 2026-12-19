using alealamia.Application.DTOs.Services;
using alealamia.Application.Interfaces.Services;
using alealamia.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace alealamia.API.Controllers;

/// <summary>The catalogue of services a client can order. Only active services are shown here.</summary>
[ApiController]
[Route("api/services")]
[Authorize]
public class ServicesController : ControllerBase
{
    private readonly IServiceManagementService _services;

    public ServicesController(IServiceManagementService services)
    {
        _services = services;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ServiceDto>>> GetActive()
        => Ok(await _services.GetAllAsync(activeOnly: true));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ServiceDto>> GetById(int id)
    {
        var service = await _services.GetByIdAsync(id);
        return service is null || !service.IsActive ? NotFound() : Ok(service);
    }
}

[ApiController]
[Route("api/admin/services")]
[Authorize(Roles = AppRoles.Admin)]
public class AdminServicesController : ControllerBase
{
    private readonly IServiceManagementService _services;

    public AdminServicesController(IServiceManagementService services)
    {
        _services = services;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ServiceDto>>> GetAll()
        => Ok(await _services.GetAllAsync(activeOnly: false));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ServiceDto>> GetById(int id)
    {
        var service = await _services.GetByIdAsync(id);
        return service is null ? NotFound() : Ok(service);
    }

    [HttpPost]
    public async Task<ActionResult<ServiceDto>> Create([FromBody] CreateServiceDto dto)
    {
        var created = await _services.CreateAsync(dto);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ServiceDto>> Update(int id, [FromBody] UpdateServiceDto dto)
        => Ok(await _services.UpdateAsync(id, dto));

    /// <summary>Services are never deleted (projects reference them); they are switched off.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Deactivate(int id)
    {
        await _services.DeactivateAsync(id);
        return NoContent();
    }
}
