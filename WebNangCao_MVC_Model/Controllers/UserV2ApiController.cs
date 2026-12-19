using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WebNangCao_MVC_Model.Data;
using WebNangCao_MVC_Model.DTOs;

namespace WebNangCao_MVC_Model.Controllers
{
    /// <summary>
    /// Controller API phiên bản 2 (an toàn - áp dụng Whitelist / Allow-list) cho thao tác hồ sơ người dùng.
    /// Đối chiếu trực tiếp với API v1 dính lỗi Mass Assignment tại UserV1ApiController (PUT /api/user/{id}).
    /// </summary>
    [ApiController]
    [Route("api/v2/user")]
    public class UserV2ApiController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ILogger<UserV2ApiController>? _logger;

        public UserV2ApiController(AppDbContext context, ILogger<UserV2ApiController>? logger = null)
        {
            _context = context;
            _logger = logger;
        }

        /// <summary>
        /// GET /api/v2/user/{id}
        /// Trả về thông tin an toàn của người dùng thông qua UserResponseDto (không rò rỉ PasswordHash).
        /// Hỗ trợ kiểm chứng trạng thái Role và IsActive trước/sau khi gọi API cập nhật.
        /// </summary>
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetUser(int id)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "ID người dùng không hợp lệ."
                });
            }

            var user = await _context.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == id);

            if (user == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = $"Không tìm thấy người dùng với ID = {id}."
                });
            }

            return Ok(new
            {
                success = true,
                data = UserResponseDto.FromEntity(user)
            });
        }

        /// <summary>
        /// PUT /api/v2/user/{id}
        /// API an toàn cập nhật thông tin người dùng, vá lỗ hổng Mass Assignment (OWASP API3:2023 / CWE-915):
        /// 1. Sử dụng UserUpdateDto (chỉ chứa FullName, Email) thay vì bind trực tiếp Entity User.
        /// 2. Kiểm tra dữ liệu đầu vào bằng DataAnnotations ([Required], [EmailAddress], [StringLength]).
        /// 3. Chỉ gán tường minh (Explicit Mapping) 2 trường FullName và Email lên thực thể hiện có trong DB.
        /// 4. Tuyệt đối không cho phép thay đổi Role, IsActive, IsBanned, PasswordHash... từ payload client.
        /// </summary>
        [HttpPut("{id:int}")]
        public async Task<IActionResult> UpdateUser(int id, [FromBody] UserUpdateDto dto)
        {
            if (id <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "ID người dùng không hợp lệ."
                });
            }

            if (dto == null || !ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            string normalizedFullName = (dto.FullName ?? string.Empty).Trim();
            string normalizedEmail = (dto.Email ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(normalizedFullName))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Họ và tên không được để trống."
                });
            }

            // Gia cố thêm sau khi Trim(): EmailAddressAttribute mặc định của .NET vẫn cho qua chuỗi chứa khoảng trắng (VD: "a @b.com")
            if (string.IsNullOrWhiteSpace(normalizedEmail)
                || normalizedEmail.Any(char.IsWhiteSpace)
                || !new EmailAddressAttribute().IsValid(normalizedEmail))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Địa chỉ Email không đúng định dạng."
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

            // Kiểm tra trùng Email với tài khoản khác (không phân biệt hoa/thường)
            // nhằm tránh lỗi 500 do vi phạm Unique Index trên cột Email của PostgreSQL
            string normalizedEmailLower = normalizedEmail.ToLower();
            bool emailExists = await _context.Users.AnyAsync(u =>
                u.Id != id && u.Email.ToLower() == normalizedEmailLower);

            if (emailExists)
            {
                return Conflict(new
                {
                    success = false,
                    message = "Email này đã được sử dụng bởi một tài khoản khác."
                });
            }

            // Gán tường minh (Explicit Mapping): chỉ sửa đúng 2 cột được phép + dấu thời gian server.
            // EF Core ChangeTracker chỉ phát sinh câu lệnh UPDATE cho 3 cột này;
            // Role, IsActive, IsBanned, PasswordHash... hoàn toàn không bị tác động.
            user.FullName = normalizedFullName;
            user.Email = normalizedEmail;
            user.LastUpdateAt = DateTime.UtcNow;

            try
            {
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException ex)
            {
                _logger?.LogWarning(ex, "Database update conflict while updating UserId={UserId} via API v2.", id);
                return Conflict(new
                {
                    success = false,
                    message = "Không thể cập nhật thông tin do xung đột dữ liệu (Email có thể đã tồn tại)."
                });
            }

            _logger?.LogInformation(
                "API v2 updated FullName/Email for UserId={UserId}. Protected fields unchanged: Role={Role}, IsActive={IsActive}.",
                user.Id, user.Role, user.IsActive);

            return Ok(new
            {
                success = true,
                message = "Cập nhật thông tin người dùng thành công.",
                data = UserResponseDto.FromEntity(user)
            });
        }
    }
}
