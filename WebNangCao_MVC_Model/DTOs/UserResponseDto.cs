using WebNangCao_MVC_Model.Models;

namespace WebNangCao_MVC_Model.DTOs
{
    /// <summary>
    /// DTO phản hồi an toàn cho API v2 của người dùng.
    /// Chỉ trả về các trường cần thiết, không bao giờ lộ PasswordHash hay các trường bảo mật nội bộ
    /// (chống Excessive Data Exposure - OWASP API3:2023).
    /// </summary>
    public class UserResponseDto
    {
        public int Id { get; set; }
        public string FullName { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime? LastUpdateAt { get; set; }

        public static UserResponseDto FromEntity(User user)
        {
            return new UserResponseDto
            {
                Id = user.Id,
                FullName = user.FullName,
                Username = user.Username,
                Email = user.Email,
                Role = user.Role,
                IsActive = user.IsActive,
                LastUpdateAt = user.LastUpdateAt
            };
        }
    }
}
