using System.ComponentModel.DataAnnotations;

namespace WebNangCao_MVC_Model.DTOs
{
    /// <summary>
    /// Data Transfer Object (DTO) dùng cho API cập nhật thông tin người dùng (PUT /api/v2/user/{id}).
    /// Áp dụng cơ chế Allow-list (Whitelist): chỉ khai báo đúng 2 thuộc tính được phép sửa là FullName và Email
    /// nhằm ngăn chặn lỗ hổng Mass Assignment (OWASP API3:2023 / CWE-915).
    /// Mọi trường nhạy cảm (Role, IsActive, IsBanned, PasswordHash, FailedLoginAttempts, LockoutEnd...)
    /// đều bị loại bỏ hoàn toàn khỏi quá trình Model Binding.
    /// </summary>
    public class UserUpdateDto
    {
        [Required(ErrorMessage = "Họ và tên không được để trống.")]
        [StringLength(100, ErrorMessage = "Họ và tên không được vượt quá 100 ký tự.")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email không được để trống.")]
        [EmailAddress(ErrorMessage = "Địa chỉ Email không đúng định dạng.")]
        [StringLength(150, ErrorMessage = "Email không được vượt quá 150 ký tự.")]
        public string Email { get; set; } = string.Empty;
    }
}
