using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NUnit.Framework;

namespace WebNangCao_MVC_KiemThu
{
    /// <summary>
    /// Kiểm thử API v1 (PUT /api/user/{id}) - chứng minh lỗ hổng Mass Assignment TỒN TẠI trước khi vá.
    /// Dùng chung tài khoản thử nghiệm với MassAssignmentTest (id = 2, hieu_mass_test, role student, IsActive = false).
    /// Mỗi test luôn khôi phục lại role = student, isActive = false để không ảnh hưởng test v2.
    /// </summary>
    [TestFixture]
    [NonParallelizable]
    public class MassAssignmentV1Test
    {
        private HttpClient _client = null!;

        private const string BaseUrl = "http://localhost:5221";
        private const int UserId = 2;

        private string V1Endpoint => $"/api/user/{UserId}";
        private string V2Endpoint => $"/api/v2/user/{UserId}";

        [SetUp]
        public void Setup()
        {
            _client = new HttpClient { BaseAddress = new Uri(BaseUrl) };
        }

        [TearDown]
        public void TearDown()
        {
            _client.Dispose();
        }

        private async Task<JsonElement> GetUser()
        {
            // Đọc trạng thái qua GET của API v2 (trả về dữ liệu an toàn, không lộ mật khẩu)
            var response = await _client.GetAsync(V2Endpoint);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("data").Clone();
        }

        // TC_V1_01: API v1 bị leo quyền - gửi role = Admin, isActive = true thì DB bị đổi thật
        [Test]
        public async Task TC_V1_01_MassAssignment_ThanhCong()
        {
            var before = await GetUser();
            Assert.That(before.GetProperty("role").GetString(), Is.EqualTo("student"));
            Assert.That(before.GetProperty("isActive").GetBoolean(), Is.False);

            var attack = new Dictionary<string, object>
            {
                ["fullName"] = "Hacker V1",
                ["email"] = $"hacker_{Guid.NewGuid():N}@example.com",
                ["role"] = "Admin",
                ["isActive"] = true
            };

            try
            {
                var response = await _client.PutAsJsonAsync(V1Endpoint, attack);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

                var after = await GetUser();
                Assert.Multiple(() =>
                {
                    Assert.That(after.GetProperty("role").GetString(), Is.EqualTo("Admin"),
                        "API v1 phải dính lỗi: Role bị client đổi thành Admin.");
                    Assert.That(after.GetProperty("isActive").GetBoolean(), Is.True,
                        "API v1 phải dính lỗi: IsActive bị client đổi thành true.");
                });
            }
            finally
            {
                await Restore(before);
            }
        }

        // TC_V1_02: Cùng payload tấn công, API v2 chặn được (đặt cạnh v1 để so sánh trực tiếp)
        [Test]
        public async Task TC_V1_02_SoSanh_V2_ChanDuoc()
        {
            var before = await GetUser();

            var attack = new Dictionary<string, object>
            {
                ["fullName"] = "Hacker V2",
                ["email"] = $"hacker_{Guid.NewGuid():N}@example.com",
                ["role"] = "Admin",
                ["isActive"] = true
            };

            try
            {
                var response = await _client.PutAsJsonAsync(V2Endpoint, attack);
                Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

                var after = await GetUser();
                Assert.Multiple(() =>
                {
                    Assert.That(after.GetProperty("role").GetString(), Is.EqualTo("student"));
                    Assert.That(after.GetProperty("isActive").GetBoolean(), Is.False);
                });
            }
            finally
            {
                await Restore(before);
            }
        }

        private async Task Restore(JsonElement before)
        {
            // Chỉ API v1 mới đổi được Role/IsActive, nên dùng chính v1 để trả tài khoản về trạng thái ban đầu
            var restore = new
            {
                fullName = before.GetProperty("fullName").GetString(),
                email = before.GetProperty("email").GetString(),
                role = "student",
                isActive = false
            };

            var response = await _client.PutAsJsonAsync(V1Endpoint, restore);
            Assert.That(response.IsSuccessStatusCode, Is.True, "Không khôi phục được tài khoản thử nghiệm.");
        }
    }
}
