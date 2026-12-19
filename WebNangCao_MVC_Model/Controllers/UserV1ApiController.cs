using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WebNangCao_MVC_Model.Data;
using WebNangCao_MVC_Model.DTOs;
using WebNangCao_MVC_Model.Models;

namespace WebNangCao_MVC_Model.Controllers
{
    /// <summary>
    /// API phiên bản 1 (CỐ Ý DÍNH LỖ HỔNG MASS ASSIGNMENT) - chỉ dùng để demo trong môn học.
    /// So sánh với API v2 đã vá tại UserV2ApiController (/api/v2/user/{id}).
    /// KHÔNG dùng controller này trong môi trường thật.
    /// </summary>
    [ApiController]
    [Route("api/user")]
    public class UserV1ApiController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<UserV1ApiController>? _logger;

        public UserV1ApiController(AppDbContext context, ILogger<UserV1ApiController>? logger = null)
        {
            _context = context;
            _logger = logger;
        }

        /// <summary>
        /// PUT /api/user/{id}
        /// LỖ HỔNG (OWASP API3:2023 / CWE-915):
        /// 1. Nhận thẳng thực thể cơ sở dữ liệu User từ body ([FromBody] User), không dùng DTO.
        /// 2. Chép toàn bộ giá trị client gửi lên vào bản ghi trong DB (SetValues).
        /// 3. Lập trình viên chỉ nhớ giữ lại Id, Username, PasswordHash, CreatedAt;
        ///    các trường nhạy cảm như Role, IsActive, IsBanned bị client ghi đè tuỳ ý.
        /// Ví dụ tấn công: { "fullName": "Hacker", "email": "x@y.com", "role": "Admin", "isActive": true }
        /// </summary>
        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateUser(int id, [FromBody] User input)
        {
            if (input == null)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Dữ liệu gửi lên không hợp lệ."
                });
            }

            var user = await _context.Users.FindAsync(id);
            if (user == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = $"Không tìm thấy người dùng với ID = {id}."
                });
            }

            // Giữ lại vài trường "nhớ ra" là quan trọng...
            input.Id = user.Id;
            input.Username = user.Username;
            input.PasswordHash = user.PasswordHash;
            input.CreatedAt = user.CreatedAt;
            input.LastUpdateAt = DateTime.UtcNow;

            // ...nhưng toàn bộ phần còn lại (Role, IsActive, IsBanned, ...) lấy nguyên từ client.
            // ĐÂY CHÍNH LÀ LỖ HỔNG MASS ASSIGNMENT.
            _context.Entry(user).CurrentValues.SetValues(input);

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger?.LogWarning(ex, "Database update conflict while updating UserId={UserId} via API v1.", id);
                return Conflict(new
                {
                    success = false,
                    message = "Không thể cập nhật thông tin do xung đột dữ liệu (Email có thể đã tồn tại)."
                });
            }

            _logger?.LogWarning(
                "API v1 (vulnerable) updated UserId={UserId}. Role={Role}, IsActive={IsActive}.",
                user.Id, user.Role, user.IsActive);

            return Ok(new
            {
                success = true,
                message = "Cập nhật thông tin người dùng thành công (API v1).",
                data = UserResponseDto.FromEntity(user)
            });
        }
    }
}
