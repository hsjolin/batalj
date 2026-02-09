using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class HealthController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new { result = "Everything is alright ❤️💚" });
    }
}
