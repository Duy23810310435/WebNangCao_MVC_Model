# BÁO CÁO PHẦN VÁ LỖI LỖ HỔNG MASS ASSIGNMENT

**Môn học:** Web an toàn  
**Chủ đề:** Lỗ hổng Mass Assignment (OWASP API3:2023 – Broken Object Property Level Authorization / CWE-915)  
**Hệ thống áp dụng:** EduTest Examination Platform (`WebNangCao_MVC_Model` – ASP.NET Core MVC / .NET 10 / PostgreSQL)  
**Người thực hiện phần vá lỗi:** Sơn  
**Ngày bảo vệ dự kiến:** 14/01  

---

## 1. Tổng quan lỗ hổng Mass Assignment và mục tiêu vá lỗi

**Mass Assignment** (hay *Over-Posting* / *Auto-Binding Vulnerability*, mã **CWE-915**, thuộc nhóm **OWASP API3:2023 – Broken Object Property Level Authorization**) xảy ra khi ứng dụng web tự động ánh xạ (bind) trực tiếp dữ liệu đầu vào từ HTTP Request (JSON body hoặc Form data) vào mô hình thực thể cơ sở dữ liệu (Database Entity) mà không giới hạn danh sách các thuộc tính được phép thay đổi.

Khi kẻ tấn công chèn thêm các trường nhạy cảm vào request (ví dụ `"role": "Admin"`, `"isActive": true`, `"isBanned": false`), hệ thống sẽ vô tình ghi đè các thuộc tính đặc quyền đó xuống cơ sở dữ liệu, dẫn đến **leo thang đặc quyền (Privilege Escalation)** hoặc **vượt qua cơ chế phê duyệt tài khoản**.

### Mục tiêu phần vá lỗi
1. Phân tích toàn bộ thực thể `User` và rà soát các luồng xử lý dữ liệu người dùng trong hệ thống EduTest.
2. Xây dựng lớp **`UserUpdateDto`** theo nguyên tắc **Allow-list (Whitelist)** chỉ gồm đúng 2 thuộc tính được phép cập nhật (`FullName`, `Email`) kèm ràng buộc kiểm tra dữ liệu (`[Required]`, `[EmailAddress]`, `[StringLength]`) và lớp **`UserResponseDto`** chống rò rỉ dữ liệu nhạy cảm (`PasswordHash`).
3. Xây dựng endpoint an toàn **`PUT /api/v2/user/{id}`** (kèm `GET /api/v2/user/{id}`) sử dụng `UserUpdateDto` và gán tường minh (Explicit Mapping) để so sánh trực tiếp với API v1 dính lỗi (`PUT /api/user/{id}`).
4. Vá triệt để luồng **Đăng ký tài khoản** (`POST /Account/Register`, `RegisterViewModel`, `Views/Account/Index.cshtml`, `auth.js`) để server **luôn gán cứng vai trò `student`**, ngăn hoàn toàn khả năng giả mạo `Role` qua DevTools/Postman.

---

## 2. Phân tích thực thể `User` và phân loại mức độ rủi ro

Dựa trên `WebNangCao_MVC_Model/Models/User.cs` và cấu hình ràng buộc cơ sở dữ liệu tại `WebNangCao_MVC_Model/Data/Fluent_API/UserConfiguration.cs`, bảng `Users` gồm 15 thuộc tính. Bảng dưới đây phân loại rõ thuộc tính nào **được phép** và **không được phép** nhận từ người dùng khi cập nhật hồ sơ:

| Thuộc tính (`User`) | Kiểu dữ liệu / Ràng buộc DB | Cho phép user sửa qua API v2? | Rủi ro nếu bị Mass Assignment |
| :--- | :--- | :---: | :--- |
| `FullName` | `string`, `Required`, `MaxLength(100)` | **Có (Allow-list)** | Thấp (thông tin hiển thị cá nhân) |
| `Email` | `string`, `Required`, `MaxLength(150)`, `Unique` | **Có (Allow-list)** | Trung bình (cần validate `[EmailAddress]` & kiểm tra trùng) |
| `Id` | `int`, Primary Key | **Không** | Ghi đè/thao túng định danh bản ghi |
| `Username` | `string`, `MaxLength(50)`, `Unique` | **Không** | Thay đổi tên đăng nhập, gây xung đột định danh |
| `PasswordHash` | `string`, BCrypt hash | **Không** | Chiếm đoạt tài khoản bằng cách tự đặt hash mật khẩu |
| `Role` | `string`, `MaxLength(20)`, default `"student"` | **Không** | **Nghiêm trọng:** Leo thang đặc quyền thành `"Admin"` hoặc `"instructor"` |
| `IsActive` | `bool` | **Không** | **Nghiêm trọng:** Tự kích hoạt tài khoản chưa được Admin phê duyệt |
| `IsBanned` / `BanReason` | `bool` / `string` | **Không** | **Cao:** Tự mở khóa tài khoản đang bị Admin cấm |
| `FailedLoginAttempts` / `LockoutEnd` | `int` / `DateTime?` | **Không** | **Cao:** Vượt qua cơ chế chống Brute-Force (reset bộ đếm khóa) |
| `CreatedAt` / `LastLoginAt` / `LastUpdateAt` / `TotalOnlineMinutes` | `DateTime` / `int` | **Không** | Làm sai lệch nhật ký kiểm toán và thống kê hệ thống |
| `UserGroups` | `ICollection<UserGroup>` | **Không** | Tự thêm mình vào các lớp học/kỳ thi không được phép |

---

## 3. Nguyên nhân gốc rễ tại hai điểm yếu trong dự án

### 3.1. Điểm yếu 1 – API cập nhật người dùng cũ (`PUT /api/user/{id}`)
- Endpoint `PUT /api/user/{id}` nhận trực tiếp thực thể cơ sở dữ liệu `[FromBody] User` và cập nhật thẳng vào `AppDbContext`.
- Khi kẻ tấn công gửi payload có chứa `"role": "Admin"` và `"isActive": true`, trình giải tuần tự JSON (`System.Text.Json`) tự động gán các giá trị này vào đối tượng `User` và EF Core ghi đè thẳng xuống bảng `Users` trong PostgreSQL.

### 3.2. Điểm yếu 2 – Trang Đăng ký (`POST /Account/Register`)
Qua kiểm tra mã nguồn hiện có của hệ thống, phát hiện lỗ hổng Mass Assignment nghiêm trọng tương tự ngay trong chức năng Đăng ký:
1. **`Models/AuthViewModels.cs`:** `RegisterViewModel` khai báo công khai thuộc tính `public string Role { get; set; } = "student";`.
2. **`Views/Account/Index.cshtml`:** Form đăng ký đặt thẻ ẩn `<input type="hidden" asp-for="Register.Role" id="input-role-register" value="student" />` và `wwwroot/js/auth.js` gán giá trị từ dropdown vào thẻ ẩn này.
3. **`Controllers/AccountController.cs` (trước khi vá):**
   ```csharp
   var newUser = new User
   {
       FullName = model.Register.Name,
       Username = model.Register.Username,
       Email = model.Register.Email,
       PasswordHash = hashPassword,
       Role = model.Register.Role ?? "student", // LỖ HỔNG: Tin tưởng Role từ client!
       IsActive = false
   };
   ```
4. **Lỗi logic nghiêm trọng đi kèm:** Khối kiểm tra `if (newUser.IsActive == false)` vốn bị viết **lồng sai bên trong** nhánh `if (newUser.Role == "student")` và `if (defaultGroup != null)`. Do đó, khi kẻ tấn công đổi `Register.Role` thành `"Admin"` (qua DevTools F12 hoặc Postman), điều kiện `newUser.Role == "student"` bị sai -> **vượt qua luôn chốt chặn chờ duyệt** và được `HttpContext.SignInAsync` cấp ngay Cookie quyền `Admin`!

---

## 4. Kiến trúc và giải pháp vá lỗi chi tiết

### 4.1. Sơ đồ luồng xử lý Trước và Sau khi vá

```mermaid
flowchart LR
    subgraph V1["API v1 - Dính lỗ hổng (PUT /api/user/{id})"]
        A1["Client Payload<br/>FullName, Email,<br/>role: Admin, isActive: true"] --> B1["Model Binding trực tiếp<br/>vào Entity User"]
        B1 --> C1["Lưu thẳng vào DB"]
        C1 --> D1["Bị leo quyền Admin<br/>và tự kích hoạt tài khoản"]
    end

    subgraph V2["API v2 - Đã vá lỗi (PUT /api/v2/user/{id})"]
        A2["Client Payload<br/>FullName, Email,<br/>role: Admin, isActive: true"] --> B2["Model Binding qua UserUpdateDto<br/>Chỉ nhận FullName, Email"]
        B2 --> C2["Validate DataAnnotations<br/>Required, EmailAddress, StringLength"]
        C2 --> D2["Explicit Mapping lên bản ghi DB<br/>Chỉ cập nhật FullName, Email, LastUpdateAt"]
        D2 --> E2["Role và IsActive bất biến<br/>Trả về UserResponseDto an toàn"]
    end
```

### 4.2. Thiết kế DTO theo nguyên tắc Allow-list (Whitelist)

#### a) `WebNangCao_MVC_Model/DTOs/UserUpdateDto.cs`
Thay vì dùng danh sách đen (*block-list* – dễ bỏ sót khi bảng `Users` bổ sung cột mới trong tương lai), hệ thống áp dụng **Allow-list DTO** chỉ khai báo đúng 2 trường `FullName` và `Email`:

```csharp
using System.ComponentModel.DataAnnotations;

namespace WebNangCao_MVC_Model.DTOs
{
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
```

**Lưu ý kỹ thuật đặc thù của dự án:**
Trong `Program.cs` (dòng 26), hệ thống đã cấu hình `options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;`. Do đó, .NET không tự sinh `[Required]` ngầm cho kiểu `string`. Việc gắn tường minh `[Required]`, `[EmailAddress]` và `[StringLength]` (khớp `HasMaxLength(100)` / `HasMaxLength(150)` trong `UserConfiguration.cs`) trên `UserUpdateDto` là bắt buộc để đảm bảo kiểm soát đầu vào chặt chẽ và chống lỗi tràn độ dài cột DB.

#### b) `WebNangCao_MVC_Model/DTOs/UserResponseDto.cs`
Bổ sung DTO đầu ra để chuẩn hóa dữ liệu trả về (`Id`, `FullName`, `Username`, `Email`, `Role`, `IsActive`, `LastUpdateAt`), tuyệt đối không trả về thực thể `User` gốc nhằm ngăn rò rỉ `PasswordHash`, `FailedLoginAttempts`, `LockoutEnd` hay `BanReason` (phòng chống *Excessive Data Exposure* – cũng thuộc OWASP API3:2023).

---

### 4.3. Xây dựng API an toàn `PUT /api/v2/user/{id}`

Tệp: `WebNangCao_MVC_Model/Controllers/UserV2ApiController.cs`  
Route gốc: `[Route("api/v2/user")]` với thuộc tính `[ApiController]` (tách riêng controller nhằm tránh xung đột mã nguồn khi gộp nhánh với API v1 của Chiến).

Các lớp phòng vệ được cài đặt tuần tự trong `UpdateUser(int id, [FromBody] UserUpdateDto dto)`:

1. **Chặn ở tầng Model Binding:** Tham số đầu vào là `[FromBody] UserUpdateDto dto`. Mọi thuộc tính không nằm trong `UserUpdateDto` (như `role`, `isActive`, `isBanned`, `passwordHash`...) tự động bị `System.Text.Json` loại bỏ hoàn toàn.
2. **Kiểm tra dữ liệu đầu vào (`[Required]`, `[EmailAddress]`, `[StringLength]`):** Nhờ `[ApiController]` kết hợp kiểm tra tường minh `if (dto == null || !ModelState.IsValid) return BadRequest(ModelState);`, các request thiếu `FullName`, để trống hoặc sai định dạng `Email` đều bị từ chối ngay với mã **HTTP 400 Bad Request**.
3. **Kiểm tra ID và tồn tại bản ghi:** Trả về **400 Bad Request** nếu `id <= 0` và **404 Not Found** nếu không tìm thấy `User` trong cơ sở dữ liệu.
4. **Chuẩn hóa và chống trùng Email:** Loại bỏ khoảng trắng thừa bằng `.Trim()` và kiểm tra trùng Email không phân biệt chữ hoa/thường với các tài khoản khác (`u.Id != id && u.Email.ToLower() == normalizedEmail.ToLower()`). Nếu trùng, trả về **409 Conflict** thay vì để PostgreSQL ném lỗi `500 Internal Server Error` do vi phạm Unique Index.
5. **Gán tường minh (Explicit Mapping):** Chỉ gán đích danh 2 trường được phép và dấu thời gian cập nhật của server trên thực thể đang được EF Core theo dõi:
   ```csharp
   user.FullName = normalizedFullName;
   user.Email = normalizedEmail;
   user.LastUpdateAt = DateTime.UtcNow;
   await _context.SaveChangesAsync();
   ```
   Nhờ cơ chế Change Tracking của EF Core, câu lệnh SQL `UPDATE "Users"` sinh ra chỉ cập nhật đúng 3 cột `"FullName"`, `"Email"`, `"LastUpdateAt"`, đảm bảo tuyệt đối các cột `"Role"`, `"IsActive"`, `"IsBanned"`, `"PasswordHash"` không bao giờ bị sửa đổi.
6. **Xử lý ngoại lệ & phản hồi an toàn:** Bắt `DbUpdateException` để tránh rò rỉ chi tiết lỗi SQL/stack trace (CWE-209) và trả kết quả qua `UserResponseDto.FromEntity(user)`. Ngoài ra, controller cung cấp thêm `GET /api/v2/user/{id}` trả về `UserResponseDto` phục vụ kiểm tra trạng thái người dùng an toàn trên Postman/NUnit.

---

### 4.4. Vá lỗi trang Đăng ký để luôn gán cứng `student`

Giải pháp được triển khai đồng bộ trên **cả tầng Backend lẫn Frontend** (Defense-in-Depth):

| Tệp đã chỉnh sửa | Thay đổi bảo mật đã thực hiện | Tác dụng |
| :--- | :--- | :--- |
| `Models/AuthViewModels.cs` | Xóa bỏ hoàn toàn thuộc tính `Role` khỏi `RegisterViewModel`. | Ngăn chặn Model Binding nhận trường `Register.Role` ngay từ tầng mô hình dữ liệu. |
| `Controllers/AccountController.cs` | 1. Gán cứng `Role = "student"`, `IsActive = false`, `IsBanned = false` phía server.<br/>2. Đưa chốt chặn `if (!newUser.IsActive)` ra ngoài khối `if (defaultGroup != null)` và gọi `ModelState.Clear()` trước khi hiển thị thông báo chờ duyệt.<br/>3. Chuẩn hóa `.Trim()` và kiểm tra trùng `Username`/`Email` không phân biệt hoa/thường.<br/>4. Cố định `ClaimTypes.Role = "student"` và điều hướng `Student/Dashboard` ở nhánh fallback. | Kẻ tấn công dù dùng DevTools, Burp Suite hay Postman gửi `Register.Role=Admin` vẫn luôn tạo tài khoản `student` ở trạng thái chờ Admin phê duyệt; khắc phục luôn lỗi bỏ qua phê duyệt khi không có nhóm mặc định và lỗi vượt kiểm tra trùng lặp bằng chữ hoa/khoảng trắng. |
| `Validators/AuthValidators.cs` | Bổ sung `.MaximumLength(100)` cho `Name`, `.MaximumLength(50)` cho `Username`, `.MaximumLength(150)` cho `Email` trong `RegisterValidator`. | Khớp giới hạn cột trong `UserConfiguration.cs`, chống lỗi crash 500 khi gửi chuỗi quá dài. |
| `Views/Account/Index.cshtml`, `wwwroot/js/auth.js`, `wwwroot/css/auth.css`, `Resources/SharedResource.*.resx` | 1. Gỡ bỏ `<input type="hidden" asp-for="Register.Role" id="input-role-register" />`.<br/>2. Ẩn dropdown chọn vai trò khi người dùng chuyển sang tab Đăng ký (chỉ hiển thị ở tab Đăng nhập).<br/>3. Hiển thị thông báo đa ngôn ngữ (`RegisterStudentRoleNotice`) khẳng định tài khoản đăng ký mới luôn mang vai trò Học viên (`student`). | Giao diện minh bạch, loại bỏ trường ẩn gây nhầm lẫn và nhất quán với chính sách phân quyền phía server (vai trò Giảng viên/Quản trị viên chỉ do Admin cấp trong trang quản trị). |

#### Đối chiếu mã nguồn `AccountController.Register` (Trước vs Sau)

**Trước khi vá (dính lỗi Mass Assignment & bỏ qua duyệt):**
```csharp
var newUser = new User
{
    FullName = model.Register.Name,
    Username = model.Register.Username,
    Email = model.Register.Email,
    PasswordHash = hashPassword,
    Role = model.Register.Role ?? "student", // Nhận thẳng Role từ client
    IsActive = false
};
```

**Sau khi vá (an toàn):**
```csharp
var newUser = new User
{
    FullName = model.Register.Name,
    Username = model.Register.Username,
    Email = model.Register.Email,
    PasswordHash = hashPassword,
    Role = "student", // Luôn gán cứng "student" phía server
    IsActive = false, // Luôn chờ Admin phê duyệt
    IsBanned = false,
    CreatedAt = DateTime.UtcNow
};
```

---

## 5. Bảng tổng hợp đối chiếu Trước và Sau khi vá lỗi

| Tiêu chí kiểm tra | Trước khi vá (`PUT /api/user/{id}` & Register cũ) | Sau khi vá (`PUT /api/v2/user/{id}` & Register mới) |
| :--- | :--- | :--- |
| Kiểu tham số nhận vào API cập nhật | Entity `User` (toàn bộ 15 thuộc tính DB) | `UserUpdateDto` (chỉ 2 thuộc tính `FullName`, `Email`) |
| Validation dữ liệu đầu vào API | Không có hoặc không đầy đủ | `[Required]`, `[EmailAddress]`, `[StringLength]` + check trùng Email (`409`) |
| Gửi payload độc hại `"role": "Admin", "isActive": true` | **Thất bại bảo mật:** DB bị ghi đè thành `Role = "Admin"`, `IsActive = true` (leo thang đặc quyền) | **An toàn:** `role` và `isActive` bị bỏ qua hoàn toàn; DB giữ nguyên `Role = "student"`, `IsActive` không đổi |
| Dữ liệu phản hồi (Response) | Có nguy cơ trả nguyên Entity `User` kèm `PasswordHash` | Trả về `UserResponseDto`, ẩn hoàn toàn `PasswordHash` và thông tin nội bộ |
| Chèn `Register.Role=Admin` ở trang Đăng ký | **Thất bại bảo mật:** Tạo được user `Role = "Admin"` và vượt qua luôn bước duyệt Admin | **An toàn:** `RegisterViewModel` không có `Role`, server ép `Role = "student"` và `IsActive = false` |

---

## 6. Kịch bản kiểm thử đề xuất (Phối hợp cùng Hiếu với Postman & NUnit)

Các kịch bản dưới đây dùng để chạy kiểm chứng so sánh giữa API v1 (`PUT /api/user/{id}`) và API v2 (`PUT /api/v2/user/{id}`) cũng như trang Đăng ký (thay `{id}` bằng ID một tài khoản `student` mẫu có `IsActive = false`, ví dụ `id = 2`):

| Mã TC | Endpoint / Chức năng | Dữ liệu gửi lên (Request) | Kết quả kỳ vọng sau khi vá |
| :---: | :--- | :--- | :--- |
| **TC01** | `PUT /api/v2/user/{id}` (Request bình thường) | `{"fullName": "Nguyen Van B", "email": "nguyenvanb@edutest.vn"}` | **HTTP 200 OK**, cập nhật đúng `FullName` và `Email`; `Role` giữ nguyên `"student"`, `IsActive` giữ nguyên `false`. |
| **TC02** | `PUT /api/v2/user/{id}` (Tấn công Mass Assignment) | `{"fullName": "Hacker", "email": "hacker@edutest.vn", "role": "Admin", "isActive": true, "isBanned": false}` | **HTTP 200 OK**, chỉ cập nhật `FullName`/`Email`. Kiểm tra response & PostgreSQL: **`Role` vẫn là `"student"`**, **`IsActive` vẫn là `false`** (chặn hoàn toàn leo quyền). |
| **TC03** | `PUT /api/v2/user/{id}` (Sai Validation `[Required]` / `[EmailAddress]`) | `{"fullName": "", "email": "email-khong-hop-le"}` | **HTTP 400 Bad Request** kèm thông báo lỗi cho cả `FullName` và `Email`; DB không bị thay đổi. |
| **TC04** | `PUT /api/v2/user/{id}` (Email trùng tài khoản khác) | `{"fullName": "Nguyen Van B", "email": "admin123@gmail.com"}` | **HTTP 409 Conflict** với thông báo email đã được sử dụng (không gây lỗi 500). |
| **TC05** | `PUT /api/v2/user/99999` (User không tồn tại) | `{"fullName": "Test", "email": "test@edutest.vn"}` | **HTTP 404 Not Found**. |
| **TC06** | `POST /Account/Register` (Giả mạo `Register.Role=Admin`) | Gửi form đăng ký hợp lệ kèm tham số ẩn `Register.Role=Admin` bằng Postman/curl | Tài khoản được tạo trong PostgreSQL luôn có **`Role = "student"`** và **`IsActive = false`**, bị chuyển về tab Đăng nhập kèm thông báo chờ Admin phê duyệt. |

### Gợi ý lệnh `curl` kiểm thử nhanh (khi web chạy tại `https://localhost:7001`)

```bash
# TC01: Cập nhật hợp lệ trên API v2
curl -k -X PUT https://localhost:7001/api/v2/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"Nguyen Van B","email":"nguyenvanb@edutest.vn"}'

# TC02: Tấn công Mass Assignment trên API v2 (kỳ vọng Role vẫn là student, IsActive không đổi)
curl -k -X PUT https://localhost:7001/api/v2/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"Hacker","email":"hacker@edutest.vn","role":"Admin","isActive":true}'

# TC03: Kiểm tra validation [Required] và [EmailAddress] (kỳ vọng 400 Bad Request)
curl -k -X PUT https://localhost:7001/api/v2/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"","email":"khong-dung-dinh-dang"}'

# Kiểm tra lại trạng thái an toàn của User trong DB qua GET API v2
curl -k https://localhost:7001/api/v2/user/2
```

### Kết quả chụp màn hình kiểm thử (ghép ảnh từ Hiếu giai đoạn 04–08/01)
- *[Chèn ảnh 1: Kết quả Postman gọi `PUT /api/user/{id}` (API cũ) bị leo quyền `role = "Admin"`, `isActive = true`]*
- *[Chèn ảnh 2: Kết quả Postman gọi `PUT /api/v2/user/{id}` (API mới) với cùng payload độc hại -> `role` giữ nguyên `"student"`, `isActive` giữ nguyên `false`]*
- *[Chèn ảnh 3: Kết quả Postman test validation `[Required]` / `[EmailAddress]` trả về `400 Bad Request`]*
- *[Chèn ảnh 4: Kết quả chạy Test Explorer NUnit trong `WebNangCao_MVC_KiemThu` (API cũ fail, API mới pass)]*

---

## 7. Rà soát mở rộng & Khuyến nghị bảo mật nâng cao (Production)

### 7.1. Rà soát bổ sung trong toàn dự án
Trong quá trình kiểm toán mã nguồn toàn dự án, nhóm ghi nhận thêm một điểm tiềm ẩn rủi ro Mass Assignment cần lưu ý khi mở rộng hệ thống:
- Tại `Controllers/AdminController.cs` (dòng 81), action `UpdateSystemConfig([FromBody] SystemConfig model)` đang nhận trực tiếp thực thể `SystemConfig` (dù đã có sẵn lớp `Models/SystemConfigDto.cs` và controller có gán tường minh từng trường). Tuy đã có `[Authorize(Roles = "Admin")]` bảo vệ, về chuẩn kiến trúc nên chuyển tham số sang `SystemConfigDto` để thống nhất hoàn toàn mô hình DTO.

### 7.2. Phòng vệ nhiều lớp (Defense-in-Depth) khi triển khai thực tế
1. **Xác thực & Chống IDOR/BOLA (OWASP API1:2023):** Trong phạm vi demo môn học, `PUT /api/v2/user/{id}` được mở để Postman/NUnit đối chiếu trực tiếp với `PUT /api/user/{id}` về lỗ hổng Mass Assignment. Khi đưa lên Production, cần bổ sung `[Authorize]` kết hợp kiểm tra quyền sở hữu tài nguyên: chỉ cho phép chính chủ (`ClaimTypes.NameIdentifier == id`) hoặc `Admin` mới được cập nhật hồ sơ của `id` đó (nếu không khớp trả về `403 Forbid`).
2. **Từ chối cứng thuộc tính lạ (Strict Mode – .NET 8/10):** Nếu yêu cầu nghiệp vụ muốn trả lỗi ngay `400 Bad Request` khi client gửi bất kỳ trường lạ nào (thay vì âm thầm bỏ qua), có thể gắn thêm `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` lên `UserUpdateDto`.
3. **Ghi nhận nhật ký bảo mật (Security Audit Logging):** Ghi log sự kiện cập nhật hồ sơ kèm IP, UserId thực hiện và các thuộc tính đã thay đổi để phục vụ điều tra sự cố.

---

## 8. Chuẩn bị câu hỏi vấn đáp bảo vệ (Tham khảo cho sáng 14/01)

1. **Tại sao nên dùng DTO (Allow-list) thay vì `[Bind(Exclude = "Role,IsActive")]` (Block-list)?**  
   - *Trả lời:* Block-list rất dễ bỏ sót khi bảng `Users` phát sinh thêm cột nhạy cảm mới trong tương lai (ví dụ `IsBanned`, `LockoutEnd`, `FailedLoginAttempts`... nếu quên thêm vào danh sách chặn là lập tức dính lỗi). Ngược lại, DTO Allow-list chỉ khai báo duy nhất những trường được phép sửa (`FullName`, `Email`), nên mọi cột mới thêm vào bảng `Users` mặc định đều an toàn.
2. **Tại sao vẫn cần gán tường minh từng thuộc tính (`user.FullName = ...; user.Email = ...;`) khi đã dùng `UserUpdateDto`?**  
   - *Trả lời:* Áp dụng nguyên tắc *Defense-in-Depth* (phòng vệ nhiều lớp) và đảm bảo EF Core ChangeTracker chỉ phát sinh câu lệnh SQL `UPDATE` cho đúng các cột được thay đổi, không ghi đè mất dữ liệu cũ (`PasswordHash`, `Username`, `Role`, `CreatedAt`...).
3. **Trong `Program.cs` của dự án có dòng gì đáng chú ý ảnh hưởng trực tiếp tới `[Required]` trên `UserUpdateDto`?**  
   - *Trả lời:* `Program.cs` bật `SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true`, nên ASP.NET Core không tự động coi `string` là bắt buộc. Vì vậy phải gắn tường minh `[Required]` cùng `[EmailAddress]` và `[StringLength]` trên `UserUpdateDto`.
4. **Tại sao ngoài việc bỏ `<input type="hidden" asp-for="Register.Role" />` trên giao diện vẫn bắt buộc phải xóa `Role` khỏi `RegisterViewModel` và gán cứng `Role = "student"` ở Controller?**  
   - *Trả lời:* Mọi kiểm soát phía Client (HTML/JS) đều có thể bị vượt qua dễ dàng bằng DevTools, Postman, curl hoặc Burp Suite. Do đó, kiểm soát phân quyền và gán vai trò mặc định bắt buộc phải được thực thi ở phía Server.
