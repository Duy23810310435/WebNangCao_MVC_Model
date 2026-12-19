namespace WebNangCao_MVC_Model.Models
{
    //Truy cập: Validators/AuthValidator để sử dụng FluentAPI / FluentValidation
    public class AuthViewModels
    {
        public LoginViewModel Login { get; set; } = new LoginViewModel();
        public RegisterViewModel Register { get; set; } = new RegisterViewModel();
        public string ActiveTab { get; set; } = "login";
    }
    public class LoginViewModel
    {
        public string UsernameOrEmail { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public class RegisterViewModel
    {
        public string Name { get; set; } = string.Empty;
        public string Username { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string ConfirmPassword { get; set; } = string.Empty;
        // Đã loại bỏ thuộc tính Role khỏi RegisterViewModel để chặn Mass Assignment / Leo thang đặc quyền.
        // Vai trò của tài khoản mới đăng ký luôn được server gán cứng là "student" trong AccountController.
    }
}
