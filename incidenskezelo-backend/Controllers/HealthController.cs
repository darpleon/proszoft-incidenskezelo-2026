using incidenskezelo_backend.Contracts;
using incidenskezelo_backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace incidenskezelo_backend.Controllers
{
    [ApiController]
    [AllowAnonymous]
    [Route("api/[controller]")]
    public class HealthController(HealthService healthService) : ControllerBase
    {
        [HttpGet(Name = "GetHealth")]
        public async Task<ActionResult<HealthResponse>> Get(CancellationToken cancellationToken)
        {
            return Ok(await healthService.GetAsync(cancellationToken));
        }
    }
}
