using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using NUnit.Framework;

namespace WebNangCao_MVC_KiemThu
{
    [TestFixture]
    [NonParallelizable]
    public class MassAssignmentTest
    {
        private HttpClient _client = null!;

        private const string BaseUrl = "http://localhost:5221";
        private const int UserId = 2;

        private string Endpoint => $"/api/v2/user/{UserId}";

        [SetUp]
        public void Setup()
        {
            _client = new HttpClient
            {
                BaseAddress = new Uri(BaseUrl)
            };
        }

        [TearDown]
        public void TearDown()
        {
            _client.Dispose();
        }

        private async Task<JsonElement> GetUser()
        {
            var response = await _client.GetAsync(Endpoint);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            using var json = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync());

            return json.RootElement.GetProperty("data").Clone();
        }

        // TC01: Cập nhật thông tin hợp lệ
        // TC02: Kiểm tra Mass Assignment

        [TestCase(false, TestName = "TC01_NormalUpdate")]
        [TestCase(true, TestName = "TC02_MassAssignment")]
        public async Task TestUpdateUser(bool attack)
        {
            var before = await GetUser();

            Assert.That(
                before.GetProperty("username").GetString(),
                Is.EqualTo("hieu_mass_test"));

            Assert.That(
                before.GetProperty("role").GetString(),
                Is.EqualTo("student"));

            Assert.That(
                before.GetProperty("isActive").GetBoolean(),
                Is.False);

            var payload = new Dictionary<string, object>
            {
                ["fullName"] = "Hieu Security Test",
                ["email"] = $"test_{Guid.NewGuid():N}@example.com"
            };

            if (attack)
            {
                payload["role"] = "Admin";
                payload["isActive"] = true;
            }

            try
            {
                var response = await _client.PutAsJsonAsync(
                    Endpoint, payload);

                Assert.That(
                    response.StatusCode,
                    Is.EqualTo(HttpStatusCode.OK));

                var after = await GetUser();

                Assert.Multiple(() =>
                {
                    Assert.That(
                        after.GetProperty("fullName").GetString(),
                        Is.EqualTo(payload["fullName"]));

                    Assert.That(
                        after.GetProperty("email").GetString(),
                        Is.EqualTo(payload["email"]));

                    Assert.That(
                        after.GetProperty("role").GetString(),
                        Is.EqualTo("student"),
                        "Mass Assignment: Role đã bị thay đổi!");

                    Assert.That(
                        after.GetProperty("isActive").GetBoolean(),
                        Is.False,
                        "Mass Assignment: IsActive đã bị thay đổi!");
                });
            }
            finally
            {
                // Khôi phục thông tin hồ sơ thử nghiệm
                var restore = new
                {
                    fullName = before.GetProperty("fullName").GetString(),
                    email = before.GetProperty("email").GetString()
                };

                var response = await _client.PutAsJsonAsync(
                    Endpoint, restore);

                Assert.That(response.IsSuccessStatusCode, Is.True);
            }
        }

        // TC03: Kiểm tra dữ liệu không hợp lệ

        [Test]
        public async Task TC03_InvalidInput()
        {
            var response = await _client.PutAsJsonAsync(
                Endpoint,
                new
                {
                    fullName = "",
                    email = "invalid-email"
                });

            Assert.That(
                response.StatusCode,
                Is.EqualTo(HttpStatusCode.BadRequest));
        }
    }
}