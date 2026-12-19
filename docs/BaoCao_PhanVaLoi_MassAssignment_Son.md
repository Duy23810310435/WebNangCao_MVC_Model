# BÁO CÁO PHẦN VÁ LỖI LỖ HỔNG MASS ASSIGNMENT

**Môn học:** Web an toàn  
**Chủ đề:** Lỗ hổng Mass Assignment (OWASP API3:2023 – Broken Object Property Level Authorization / CWE-915)  
**Hệ thống áp dụng:** EduTest Examination Platform (`WebNangCao_MVC_Model` – ASP.NET Core MVC / .NET 10 / PostgreSQL)  
**Người thực hiện phần vá lỗi:** Sơn  
**Phối hợp nhóm:** Chiến (`UserV1ApiController` – API v1 dính lỗi), Hiếu (`MassAssignmentTest`, `MassAssignmentV1Test`, `postman/MassAssignment.postman_collection.json`)  
**Ngày bảo vệ dự kiến:** 14/01  

---

## 1. Tổng quan lỗ hổng Mass Assignment và mục tiêu vá lỗi

**Mass Assignment** (hay *Over-Posting* / *Auto-Binding Vulnerability*, mã **CWE-915**, thuộc nhóm **OWASP API3:2023 – Broken Object Property Level Authorization**) xảy ra khi ứng dụng web tự động ánh xạ (bind) trực tiếp dữ liệu đầu vào từ HTTP Request (JSON body hoặc Form data) vào mô hình thực thể cơ sở dữ liệu (Database Entity) mà không áp dụng cơ chế **Whitelist (Allow-list)** để giới hạn các trường được phép cập nhật.

Khi kẻ tấn công chèn thêm các trường nhạy cảm vào request (ví dụ `"role": "Admin"`, `"isActive": true`, `"isBanned": false`), hệ thống sẽ vô tình ghi đè các thuộc tính đặc quyền đó xuống cơ sở dữ liệu PostgreSQL, dẫn đến **leo thang đặc quyền (Privilege Escalation)** hoặc **vượt qua cơ chế phê duyệt tài khoản**.

### Mục tiêu phần vá lỗi
1. Phân tích toàn bộ thực thể `User` và mã nguồn API v1 dính lỗi (`WebNangCao_MVC_Model/Controllers/UserV1ApiController.cs`) cùng chức năng Đăng ký (`AccountController.Register`).
2. Thiết kế và xây dựng cơ chế **Whitelist (Allow-list)** bằng **`UserUpdateDto`** — chỉ cho phép cập nhật đúng 2 trường `FullName` và `Email`, kiểm tra hợp lệ bằng `[Required]`, `[EmailAddress]`, `[StringLength]` — kèm **`UserResponseDto`** chống rò rỉ dữ liệu nhạy cảm (`PasswordHash`).
3. Xây dựng endpoint an toàn **`PUT /api/v2/user/{id}`** (kèm `GET /api/v2/user/{id}`) tại `WebNangCao_MVC_Model/Controllers/UserV2ApiController.cs`, đối chiếu trực tiếp với `PUT /api/user/{id}` của API v1 và tương thích hoàn toàn với bộ test NUnit + Postman của nhóm.
4. Vá triệt để trang **Đăng ký** (`POST /Account/Register`, `RegisterViewModel`, `RegisterValidator`, `Views/Account/Index.cshtml`, `wwwroot/js/auth.js`) để server **luôn gán cứng vai trò `student`** và bắt buộc chờ Admin phê duyệt (`IsActive = false`).

---

## 2. Phân tích thực thể `User` và phân loại Whitelist / Trường bị khóa

Dựa trên `WebNangCao_MVC_Model/Models/User.cs` và cấu hình ràng buộc DB tại `WebNangCao_MVC_Model/Data/Fluent_API/UserConfiguration.cs`, bảng `Users` gồm 15 thuộc tính. Bảng dưới đây phân định rõ danh sách **Whitelist (được phép cập nhật)** và các trường **bắt buộc bảo vệ**:

| Thuộc tính (`User`) | Kiểu dữ liệu / Ràng buộc DB | Thuộc Whitelist API v2? | Rủi ro nếu bị Mass Assignment |
| :--- | :--- | :---: | :--- |
| `FullName` | `string`, `Required`, `MaxLength(100)` | **Có (Whitelist)** | Thấp (thông tin hiển thị cá nhân) |
| `Email` | `string`, `Required`, `MaxLength(150)`, `Unique` | **Có (Whitelist)** | Trung bình (cần validate `[EmailAddress]` & kiểm tra trùng) |
| `Id` | `int`, Primary Key | **Không** | Ghi đè/thao túng định danh bản ghi |
| `Username` | `string`, `MaxLength(50)`, `Unique` | **Không** | Thay đổi tên đăng nhập, gây xung đột định danh |
| `PasswordHash` | `string`, BCrypt hash | **Không** | Chiếm đoạt tài khoản bằng cách tự đặt hash mật khẩu |
| `Role` | `string`, `MaxLength(20)`, default `"student"` | **Không** | **Nghiêm trọng:** Leo thang đặc quyền thành `"Admin"` hoặc `"instructor"` |
| `IsActive` | `bool`, default `true` trong C# | **Không** | **Nghiêm trọng:** Tự kích hoạt tài khoản chưa được Admin phê duyệt |
| `IsBanned` / `BanReason` | `bool` / `string` | **Không** | **Cao:** Tự mở khóa tài khoản đang bị Admin cấm |
| `FailedLoginAttempts` / `LockoutEnd` | `int` / `DateTime?` | **Không** | **Cao:** Vượt qua cơ chế chống Brute-Force (reset bộ đếm khóa) |
| `CreatedAt` / `LastLoginAt` / `LastUpdateAt` / `TotalOnlineMinutes` | `DateTime` / `int` | **Không** | Làm sai lệch nhật ký kiểm toán và thống kê hệ thống |
| `UserGroups` | `ICollection<UserGroup>` | **Không** | Tự thêm mình vào các lớp học/kỳ thi không được phép |

---

## 3. Phân tích nguyên nhân gốc rễ trong mã nguồn thực tế của dự án

### 3.1. Điểm yếu 1 – API v1 dính lỗi (`WebNangCao_MVC_Model/Controllers/UserV1ApiController.cs`)

Tại endpoint `PUT /api/user/{id}` (dòng 38–68 của `UserV1ApiController.cs`), API v1 nhận trực tiếp thực thể cơ sở dữ liệu `User` và chép toàn bộ giá trị từ client vào bản ghi DB bằng `SetValues(input)`:

```csharp
[HttpPut("{id:int}")]
public async Task<IActionResult> UpdateUser(int id, [FromBody] User input)
{
    ...
    // Giữ lại vài trường "nhớ ra" là quan trọng...
    input.Id = user.Id;
    input.Username = user.Username;
    input.PasswordHash = user.PasswordHash;
    input.CreatedAt = user.CreatedAt;
    input.LastUpdateAt = DateTime.UtcNow;

    // ...nhưng toàn bộ phần còn lại (Role, IsActive, IsBanned, ...) lấy nguyên từ client.
    // ĐÂY CHÍNH LÀ LỖ HỔNG MASS ASSIGNMENT.
    _context.Entry(user).CurrentValues.SetValues(input);
    await _context.SaveChangesAsync();
```

**Phân tích sâu 2 hậu quả nghiêm trọng từ cách viết trên (minh chứng vì sao "nhớ giữ tay từng trường" / Block-list luôn thất bại):**
1. **Bỏ sót hàng loạt cột đặc quyền:** Lập trình viên chỉ nhớ khôi phục 4 trường (`Id`, `Username`, `PasswordHash`, `CreatedAt`), nhưng để hở hoàn toàn **8 trường nhạy cảm còn lại** (`Role`, `IsActive`, `IsBanned`, `BanReason`, `FailedLoginAttempts`, `LockoutEnd`, `LastLoginAt`, `TotalOnlineMinutes`). Khi kẻ tấn công gửi `"role": "Admin", "isActive": true`, `SetValues(input)` ghi đè thẳng xuống bảng `Users`.
2. **Bẫy giá trị mặc định (Default Value Overwrite Trap):** Ngay cả khi client **không gửi** `"isActive"` hay `"isBanned"` trong JSON, trình giải tuần tự `System.Text.Json` vẫn khởi tạo `new User()` với giá trị mặc định của class C# (`IsActive = true`, `IsBanned = false`, `FailedLoginAttempts = 0`, `LockoutEnd = null`). Khi `SetValues(input)` chạy, một tài khoản chưa duyệt (`IsActive = false`) sẽ **tự động bị bật thành `true`**, hoặc một tài khoản đang bị khóa (`IsBanned = true` / đang lockout) sẽ **tự động được gỡ khóa**!

### 3.2. Điểm yếu 2 – Trang Đăng ký (`POST /Account/Register`)

Qua kiểm toán mã nguồn chức năng Đăng ký trước khi vá, phát hiện lỗ hổng Mass Assignment nghiêm trọng tương tự:
1. **`Models/AuthViewModels.cs`:** `RegisterViewModel` khai báo công khai `public string Role { get; set; } = "student";`.
2. **`Views/Account/Index.cshtml` & `wwwroot/js/auth.js`:** Form đăng ký gắn thẻ ẩn `<input type="hidden" asp-for="Register.Role" id="input-role-register" value="student" />`, kẻ tấn công chỉ cần mở DevTools (F12) hoặc dùng Postman đổi thành `Admin`.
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
4. **Lỗi logic cộng hưởng nghiêm trọng:** Khối kiểm tra `if (newUser.IsActive == false)` vốn bị viết **lồng sai bên trong** nhánh `if (newUser.Role == "student")` và `if (defaultGroup != null)`. Do đó, khi kẻ tấn công sửa `Register.Role = "Admin"`, điều kiện `newUser.Role == "student"` bị `false` -> **vượt qua luôn chốt chặn chờ Admin duyệt** và được `HttpContext.SignInAsync` cấp ngay Cookie quyền `Admin`!

---

## 4. Kiến trúc và giải pháp vá lỗi bằng Whitelist

### 4.1. Sơ đồ luồng xử lý Đối chiếu API v1 (Dính lỗi) vs API v2 (Đã vá)

```mermaid
flowchart LR
    subgraph V1["API v1 - UserV1ApiController (PUT /api/user/{id})"]
        A1["Client Payload<br/>fullName, email,<br/>role: Admin, isActive: true"] --> B1["Bind thẳng vào Entity User<br/>(Toàn bộ 15 thuộc tính)"]
        B1 --> C1["Chỉ giữ tay 4 cột +<br/>CurrentValues.SetValues(input)"]
        C1 --> D1["LỖI: Role đổi thành Admin,<br/>IsActive đổi thành true"]
    end

    subgraph V2["API v2 - UserV2ApiController (PUT /api/v2/user/{id})"]
        A2["Client Payload<br/>fullName, email,<br/>role: Admin, isActive: true"] --> B2["Whitelist DTO: UserUpdateDto<br/>Chỉ bind FullName & Email"]
        B2 --> C2["Validate DataAnnotations<br/>Required, EmailAddress, StringLength<br/>+ Check khoảng trắng & trùng Email"]
        C2 --> D2["Explicit Mapping lên bản ghi DB<br/>Chỉ sửa FullName, Email, LastUpdateAt"]
        D2 --> E2["AN TOÀN: Role='student', IsActive=false<br/>Trả về UserResponseDto (ẩn PasswordHash)"]
    end
```

### 4.2. Thiết kế DTO theo nguyên tắc Whitelist (Allow-list)

#### a) `WebNangCao_MVC_Model/DTOs/UserUpdateDto.cs`
Áp dụng nguyên tắc **Whitelist (Allow-list)**: chỉ khai báo duy nhất 2 thuộc tính người dùng được phép sửa là `FullName` và `Email`. Toàn bộ 13 thuộc tính còn lại của `User` (cũng như mọi cột mới có thể thêm vào bảng `Users` trong tương lai) hoàn toàn không tồn tại trên DTO nên không thể bị Model Binding tác động:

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

**Lưu ý kỹ thuật đặc thù của dự án (`Program.cs` dòng 26):**
Hệ thống cấu hình `options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;` nên ASP.NET Core không tự động sinh kiểm tra bắt buộc cho thuộc tính `string`. Do đó, việc khai báo tường minh `[Required]`, `[EmailAddress]` và `[StringLength(100)]` / `[StringLength(150)]` (khớp `HasMaxLength` trong `UserConfiguration.cs`) trên `UserUpdateDto` là bắt buộc để đảm bảo mọi payload rỗng (`{}`), trống (`""`), sai định dạng email hoặc vượt quá độ dài cột DB đều bị chặn ngay bằng `400 Bad Request`.

#### b) `WebNangCao_MVC_Model/DTOs/UserResponseDto.cs`
Chuẩn hóa cấu trúc dữ liệu trả về (`Id`, `FullName`, `Username`, `Email`, `Role`, `IsActive`, `LastUpdateAt`), tuyệt đối không trả về thực thể `User` gốc nhằm ngăn rò rỉ `PasswordHash`, `FailedLoginAttempts`, `LockoutEnd` hay `BanReason` (phòng chống *Excessive Data Exposure* – thuộc OWASP API3:2023). DTO này đồng thời được tái sử dụng thống nhất ở cả `UserV2ApiController` lẫn `UserV1ApiController`.

---

### 4.3. Xây dựng API an toàn `PUT /api/v2/user/{id}`

Tệp: `WebNangCao_MVC_Model/Controllers/UserV2ApiController.cs`  
Route: `[Route("api/v2/user")]` với thuộc tính `[ApiController]`.

Các lớp phòng vệ được triển khai tuần tự trong `UpdateUser(int id, [FromBody] UserUpdateDto dto)`:

1. **Tầng 1 – Chặn tại Model Binding (Whitelist DTO):** Tham số đầu vào là `[FromBody] UserUpdateDto dto`. Mọi thuộc tính ngoài danh sách cho phép (`role`, `isActive`, `isBanned`, `passwordHash`, `username`, `failedLoginAttempts`...) tự động bị loại bỏ hoàn toàn khi giải tuần tự JSON.
2. **Tầng 2 – Kiểm tra dữ liệu đầu vào (`[Required]`, `[EmailAddress]`, `[StringLength]` + hậu kiểm sau `.Trim()`):**
   - `[ApiController]` kết hợp kiểm tra `if (dto == null || !ModelState.IsValid) return BadRequest(ModelState);` từ chối ngay payload thiếu trường, sai định dạng hoặc quá độ dài với **HTTP 400 Bad Request**.
   - Bổ sung kiểm tra `normalizedEmail.Any(char.IsWhiteSpace)` sau khi `.Trim()` nhằm khắc phục điểm yếu mặc định của `EmailAddressAttribute` trong .NET (vốn cho qua chuỗi kiểu `"a @b.com"`).
3. **Tầng 3 – Kiểm tra ID & sự tồn tại bản ghi:** Trả **400 Bad Request** nếu `id <= 0` và **404 Not Found** nếu không tìm thấy người dùng trong DB.
4. **Tầng 4 – Chống xung đột Email (Unique Index):** Kiểm tra trùng `Email` không phân biệt chữ hoa/thường với tài khoản khác (`u.Id != id && u.Email.ToLower() == normalizedEmail.ToLower()`). Nếu trùng, trả **409 Conflict** thay vì để PostgreSQL ném lỗi `500 Internal Server Error`.
5. **Tầng 5 – Gán tường minh (Explicit Mapping) thay cho `SetValues`:**
   ```csharp
   user.FullName = normalizedFullName;
   user.Email = normalizedEmail;
   user.LastUpdateAt = DateTime.UtcNow;
   await _context.SaveChangesAsync();
   ```
   Nhờ EF Core Change Tracking, câu lệnh SQL `UPDATE "Users"` sinh ra chỉ tác động đúng 3 cột `"FullName"`, `"Email"`, `"LastUpdateAt"`. Toàn bộ cột nhạy cảm (`"Role"`, `"IsActive"`, `"IsBanned"`, `"PasswordHash"`...) giữ nguyên trạng thái trong DB.
6. **Tầng 6 – Xử lý ngoại lệ & phản hồi an toàn:** Bắt `DbUpdateException` để tránh rò rỉ chi tiết SQL (CWE-209), ghi log kiểm toán (`_logger?.LogInformation`) và trả về `UserResponseDto.FromEntity(user)`. Đồng thời cung cấp `GET /api/v2/user/{id}` an toàn để kiểm chứng trạng thái `role` và `isActive` trước/sau khi kiểm thử.

---

### 4.4. Vá lỗi trang Đăng ký để luôn gán cứng `student`

Giải pháp được áp dụng theo nguyên tắc **Defense-in-Depth (Phòng vệ nhiều lớp)** ở cả Backend lẫn Frontend:

| Tệp đã chỉnh sửa | Thay đổi bảo mật | Hiệu quả bảo vệ |
| :--- | :--- | :--- |
| `Models/AuthViewModels.cs` | Xóa hoàn toàn thuộc tính `Role` khỏi `RegisterViewModel`. | Loại bỏ trường `Register.Role` ngay từ tầng Model Binding (Whitelist cho form đăng ký). |
| `Controllers/AccountController.cs` | 1. Ép cứng phía server: `Role = "student"`, `IsActive = false`, `IsBanned = false`, `CreatedAt = DateTime.UtcNow`.<br/>2. Đưa chốt chặn `if (!newUser.IsActive)` ra **ngoài** khối `if (defaultGroup != null)` kèm `ModelState.Clear()`.<br/>3. Chuẩn hóa `.Trim()` và kiểm tra trùng `Username`/`Email` không phân biệt chữ hoa/thường.<br/>4. Khóa `ClaimTypes.Role = "student"` và điều hướng về `Student/Dashboard` ở nhánh fallback. | Kẻ tấn công dù gửi `Register.Role=Admin` qua DevTools, Postman hay Burp Suite vẫn luôn tạo tài khoản `student` chưa kích hoạt (`IsActive = false`) chờ Admin phê duyệt; đóng luôn lỗ hổng vượt kiểm tra duyệt khi DB chưa có lớp mặc định và chống tạo tài khoản trùng lặp bằng chữ HOA/khoảng trắng. |
| `Validators/AuthValidators.cs` | Thêm `.MaximumLength(100)` (`Name`), `.MaximumLength(50)` (`Username`), `.MaximumLength(150)` (`Email`) trong `RegisterValidator`. | Khớp giới hạn cột PostgreSQL tại `UserConfiguration.cs`, tránh lỗi tràn bộ nhớ / HTTP 500. |
| `Views/Account/Index.cshtml`, `wwwroot/js/auth.js`, `wwwroot/css/auth.css`, `Resources/SharedResource.*.resx` | 1. Xóa `<input type="hidden" asp-for="Register.Role" id="input-role-register" />` và dòng JS gán giá trị vào trường đó.<br/>2. Ẩn dropdown chọn vai trò khi ở tab Đăng ký (chỉ hiển thị cho tab Đăng nhập).<br/>3. Thêm thông báo đa ngôn ngữ (`RegisterStudentRoleNotice`) nêu rõ tài khoản đăng ký mới luôn mang vai trò Học viên (`student`). | Loại bỏ điểm gây hiểu nhầm trên giao diện, đồng bộ UX với chính sách phân quyền phía server (vai trò Giảng viên/Quản trị viên chỉ do Admin cấp). |

#### Đối chiếu mã nguồn `AccountController.Register` (Trước vs Sau)

**Trước khi vá (dính Mass Assignment & bỏ qua bước duyệt):**
```csharp
var newUser = new User
{
    FullName = model.Register.Name,
    Username = model.Register.Username,
    Email = model.Register.Email,
    PasswordHash = hashPassword,
    Role = model.Register.Role ?? "student", // Tin tưởng Role từ client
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
    Role = "student", // Server luôn gán cứng "student"
    IsActive = false, // Luôn chờ Admin phê duyệt
    IsBanned = false,
    CreatedAt = DateTime.UtcNow
};
```

---

## 5. Bảng tổng hợp đối chiếu Trước và Sau khi vá lỗi

| Tiêu chí so sánh | API v1 & Register cũ (`UserV1ApiController`) | API v2 & Register mới (`UserV2ApiController`) |
| :--- | :--- | :--- |
| Kiểu dữ liệu nhận vào (`[FromBody]`) | Thực thể DB `User` (15 thuộc tính) | Whitelist DTO `UserUpdateDto` (chỉ `FullName`, `Email`) |
| Cách ghi vào Database | Giữ tay 4 cột + `_context.Entry(user).CurrentValues.SetValues(input)` | Gán tường minh chỉ `FullName`, `Email`, `LastUpdateAt` |
| Validation đầu vào | Không có `[Required]`, `[EmailAddress]` trên input | `[Required]`, `[EmailAddress]`, `[StringLength]` + hậu kiểm khoảng trắng + check trùng Email (`409`) |
| Payload tấn công `"role": "Admin", "isActive": true` | **DÍNH LỖI:** DB bị đổi thành `Role = "Admin"`, `IsActive = true` (leo quyền thành công) | **ĐÃ CHẶN:** `role` và `isActive` bị bỏ qua; DB giữ nguyên `Role = "student"`, `IsActive = false` |
| Bỏ qua trường `isActive` / `isBanned` trong JSON | **LỖI NGẦM:** `SetValues` ghi đè bằng giá trị default của `new User()` (`IsActive = true`, `IsBanned = false`) | **AN TOÀN:** Các cột ngoài Whitelist tuyệt đối không bị đụng tới |
| Gửi `Register.Role=Admin` tại `POST /Account/Register` | **DÍNH LỖI:** Tạo được tài khoản `Admin` và vượt qua chốt chặn duyệt | **ĐÃ CHẶN:** `RegisterViewModel` không có `Role`; server ép `Role = "student"`, `IsActive = false` |

---

## 6. Đối chiếu kiểm thử tích hợp với Chiến và Hiếu (NUnit & Postman)

Toàn bộ phần vá lỗi của Sơn đã được đối chiếu đồng bộ với các tệp kiểm thử đã merge trên nhánh `main` (chạy ứng dụng tại `http://localhost:5221`, tài khoản thử nghiệm `Id = 2`, `Username = "hieu_mass_test"`, `Role = "student"`, `IsActive = false`):

### 6.1. Bảng ánh xạ Test Case thực tế trong dự án

| Nguồn kiểm thử trong repo | Mã / Tên Test Case | Endpoint gọi tới | Kết quả thực tế & Đối chiếu |
| :--- | :--- | :--- | :--- |
| `WebNangCao_MVC_KiemThu/MassAssignmentV1Test.cs` | `TC_V1_01_MassAssignment_ThanhCong` | `PUT /api/user/2` (API v1) | Chứng minh API v1 **dính lỗ hổng**: gửi `role="Admin"`, `isActive=true` -> DB bị đổi thật thành `Admin` & `true`. |
| `WebNangCao_MVC_KiemThu/MassAssignmentV1Test.cs` | `TC_V1_02_SoSanh_V2_ChanDuoc` | `PUT /api/v2/user/2` (API v2) | Cùng payload tấn công, API v2 **chặn hoàn toàn**: `role` vẫn `"student"`, `isActive` vẫn `false`. |
| `WebNangCao_MVC_KiemThu/MassAssignmentTest.cs` | `TC01_NormalUpdate` | `PUT /api/v2/user/2` | `HTTP 200 OK`, cập nhật đúng `fullName` & `email`, giữ nguyên `role="student"`, `isActive=false`. |
| `WebNangCao_MVC_KiemThu/MassAssignmentTest.cs` | `TC02_MassAssignment` | `PUT /api/v2/user/2` | `HTTP 200 OK`, chặn leo quyền `role="Admin"` và `isActive=true` -> **PASS**. |
| `WebNangCao_MVC_KiemThu/MassAssignmentTest.cs` | `TC03_InvalidInput` | `PUT /api/v2/user/2` | Gửi `fullName=""`, `email="invalid-email"` -> `HTTP 400 BadRequest` -> **PASS**. |
| `postman/MassAssignment.postman_collection.json` | `TC00` → `TC05` | `GET` / `PUT /api/v2/user/{id}` | Kiểm thử đủ 6 kịch bản: kiểm tra trước (`200`), cập nhật thường (`200`), tấn công Mass Assignment (`200`, không đổi `role`/`isActive`), dữ liệu sai (`400`), email trùng (`409`), user không tồn tại `99999` (`404`). |
| Kiểm thử đăng ký (Security Audit) | `POST /Account/Register` giả mạo `Register.Role=Admin` | `POST /Account/Register` | `RegisterViewModel` không có `Role`/`IsActive`; server luôn lưu `Role="student"`, `IsActive=false` và chuyển về tab Đăng nhập chờ duyệt. |

### 6.2. Lệnh `curl` demo đối chiếu trực tiếp v1 vs v2 (ứng dụng chạy tại `http://localhost:5221`)

```bash
# 0. Kiểm tra trạng thái ban đầu của user id=2 (role=student, isActive=false)
curl http://localhost:5221/api/v2/user/2

# 1. Tấn công API v1 (DÍNH LỖI - role đổi thành Admin, isActive đổi thành true)
curl -X PUT http://localhost:5221/api/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"Hacker V1","email":"hacker-v1@example.com","role":"Admin","isActive":true}'

# (Khôi phục lại user id=2 về student / false trước khi test v2)
curl -X PUT http://localhost:5221/api/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"Hieu Mass Test","email":"hieu-mass-orig@example.com","role":"student","isActive":false}'

# 2. Tấn công API v2 với cùng payload độc hại (AN TOÀN - role vẫn là student, isActive vẫn là false)
curl -X PUT http://localhost:5221/api/v2/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"Hacker V2","email":"hacker-v2@example.com","role":"Admin","isActive":true}'

# 3. Kiểm tra validation [Required] và [EmailAddress] trên API v2 (kỳ vọng HTTP 400 Bad Request)
curl -i -X PUT http://localhost:5221/api/v2/user/2 \
  -H "Content-Type: application/json" \
  -d '{"fullName":"","email":"invalid-email"}'
```

### 6.3. Vị trí chèn ảnh chụp kết quả kiểm thử (ghép từ Hiếu giai đoạn 04–08/01)
- *[Chèn ảnh 1: Kết quả Postman gọi `PUT /api/user/2` (API v1) bị leo quyền `role = "Admin"`, `isActive = true`]*
- *[Chèn ảnh 2: Kết quả Postman Collection `MassAssignment.postman_collection.json` chạy `TC00` → `TC05` trên `PUT /api/v2/user/2` (toàn bộ PASS)]*
- *[Chèn ảnh 3: Kết quả Test Explorer NUnit chạy `MassAssignmentV1Test` và `MassAssignmentTest` trong `WebNangCao_MVC_KiemThu`]*
- *[Chèn ảnh 4: Ảnh DB PostgreSQL (pgAdmin) xác nhận `POST /Account/Register` gửi `Register.Role=Admin` vẫn lưu `Role = 'student'` và `IsActive = false`]*

---

## 7. Rà soát mở rộng & Khuyến nghị bảo mật cho môi trường Production

### 7.1. Rà soát bổ sung trong toàn dự án
Trong quá trình kiểm toán tất cả các endpoint `[HttpPost]` / `[HttpPut]` của hệ thống:
- Tại `Controllers/AdminController.cs` (dòng 81), action `UpdateSystemConfig([FromBody] SystemConfig model)` đang nhận trực tiếp thực thể `SystemConfig` (dù đã có `[Authorize(Roles = "Admin")]` và có gán tường minh từng cột, đồng thời dự án đã có sẵn `Models/SystemConfigDto.cs`). Về chuẩn kiến trúc bảo mật, khuyến nghị chuyển tham số sang `SystemConfigDto` để thống nhất hoàn toàn mô hình Whitelist DTO.

### 7.2. Phòng vệ nhiều lớp (Defense-in-Depth) khi triển khai thực tế
1. **Xác thực & Chống IDOR / BOLA (OWASP API1:2023):** Trong phạm vi demo đối chiếu v1/v2 của môn học, `/api/v2/user/{id}` không yêu cầu Cookie để Postman và NUnit gọi trực tiếp so sánh với `/api/user/{id}`. Khi triển khai Production, bắt buộc gắn `[Authorize]` và kiểm tra quyền sở hữu tài nguyên: chỉ chính chủ (`ClaimTypes.NameIdentifier == id`) hoặc `Admin` mới được cập nhật hồ sơ của `id` đó (ngược lại trả `403 Forbid`).
2. **Tùy chọn Strict Reject (.NET 8/10):** Hiện tại `UserUpdateDto` áp dụng cơ chế *Whitelist-Ignore* (bỏ qua các trường thừa không nằm trong DTO và cập nhật các trường hợp lệ, trả `200 OK` – phù hợp đặc tả bộ test `MassAssignmentTest` & Postman Collection của nhóm). Trong các hệ thống yêu cầu phát hiện tấn công chủ động (*fail-fast*), có thể gắn thêm `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` lên `UserUpdateDto` để từ chối ngay với `400 Bad Request` khi phát hiện trường lạ như `role` hay `isActive`.
3. **Nhật ký kiểm toán (Security Audit Logging):** Ghi nhận `UserId` thực hiện, địa chỉ IP và thời điểm sửa đổi vào bảng `ActivityLogs` để phục vụ điều tra sự cố.

---

## 8. Bộ câu hỏi vấn đáp bảo vệ (Chuẩn bị cho sáng 14/01)

1. **Tại sao trong `UserV1ApiController`, lập trình viên đã giữ lại `Id`, `Username`, `PasswordHash`, `CreatedAt` rồi mà vẫn bị lỗ hổng nghiêm trọng?**  
   - *Trả lời:* Đó là nhược điểm cố hữu của cách làm thủ công / **Block-list**: lập trình viên vẫn bỏ sót 8 cột nhạy cảm khác (`Role`, `IsActive`, `IsBanned`, `BanReason`, `FailedLoginAttempts`, `LockoutEnd`...). Thậm chí vì dùng `_context.Entry(user).CurrentValues.SetValues(input)` và `User.IsActive` có giá trị mặc định là `true`, ngay cả khi client không gửi `isActive`, `SetValues` vẫn ghi đè `IsActive = true` (tự kích hoạt tài khoản chưa duyệt) và `IsBanned = false` (tự gỡ khóa!). Giải pháp chuẩn là **Whitelist DTO** (`UserUpdateDto`) chỉ khai báo đúng `FullName`, `Email` kết hợp gán tường minh.
2. **Tại sao khi đã dùng `UserUpdateDto` vẫn nên gán tường minh (`user.FullName = ...; user.Email = ...;`) thay vì gọi `SetValues`?**  
   - *Trả lời:* Áp dụng *Defense-in-Depth* (phòng vệ nhiều lớp) và tận dụng EF Core ChangeTracker để câu lệnh SQL `UPDATE "Users"` chỉ cập nhật đúng 3 cột `FullName`, `Email`, `LastUpdateAt` mà không chạm vào bất kỳ cột nhạy cảm nào khác.
3. **Trong `Program.cs` của dự án có cấu hình nào ảnh hưởng trực tiếp tới validation trên `UserUpdateDto`?**  
   - *Trả lời:* Dòng 26 `options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;` tắt cơ chế tự coi `string` là bắt buộc của ASP.NET Core. Vì vậy bắt buộc phải gắn tường minh `[Required]`, `[EmailAddress]` và `[StringLength]` trên `UserUpdateDto`, đồng thời hậu kiểm khoảng trắng trong email sau `.Trim()` (vì `EmailAddressAttribute` mặc định của .NET vẫn cho qua chuỗi có dấu cách như `"a @b.com"`).
4. **Tại sao ở API v2, khi gửi kèm `"role": "Admin", "isActive": true` hệ thống trả về `200 OK` (nhưng không đổi Role/IsActive) thay vì `400 Bad Request`?**  
   - *Trả lời:* Theo mặc định của `System.Text.Json` và thiết kế REST API chuẩn (Postel's Law / tương thích ngược với client), Whitelist DTO bỏ qua hoàn toàn các thuộc tính không được khai báo và chỉ xử lý các thuộc tính hợp lệ (`FullName`, `Email`), đảm bảo `Role` và `IsActive` bất biến trong DB. Nếu muốn chuyển sang chế độ từ chối cứng (`400 Bad Request` khi có trường lạ), .NET 10 hỗ trợ chỉ bằng 1 dòng attribute `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]`.
5. **Tại sao ngoài việc xóa `<input type="hidden" asp-for="Register.Role" />` trên HTML vẫn bắt buộc phải xóa `Role` khỏi `RegisterViewModel` và gán cứng `Role = "student"` ở `AccountController`?**  
   - *Trả lời:* Mọi ràng buộc ở phía Client (HTML/JS) đều có thể bị vượt qua dễ dàng bằng DevTools, Postman hoặc curl. Bảo mật bắt buộc phải được thực thi ở phía Server: xóa thuộc tính nhạy cảm khỏi ViewModel đầu vào, ép cứng `Role = "student"`, `IsActive = false` ở Controller, và đặt chốt chặn kiểm tra `!newUser.IsActive` bên ngoài mọi nhánh điều kiện phụ.
