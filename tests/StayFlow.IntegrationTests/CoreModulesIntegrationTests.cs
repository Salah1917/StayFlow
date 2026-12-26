using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;
using StayFlow.IntegrationTests.Fixtures;

namespace StayFlow.IntegrationTests;

[Collection(PostgresCollection.Name)]
public sealed class CoreModulesIntegrationTests : IDisposable
{
    private readonly StayFlowApiFactory _factory;

    public CoreModulesIntegrationTests(PostgresContainerFixture postgres)
    {
        _factory = new StayFlowApiFactory(postgres);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Register_become_host_upload_photo_and_read_notifications_end_to_end()
    {
        using var client = _factory.CreateClient();
        var email = $"traveler_{Guid.NewGuid():N}@example.com";

        // 1. Registering with role="host" is rejected with 422
        var badReg = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            full_name = "Nadia Mansour",
            password = "Password!1",
            role = "host"
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, badReg.StatusCode);

        // 2. Registering as guest succeeds with 201
        var regResp = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            full_name = "Nadia Mansour",
            password = "Password!1"
        });
        Assert.Equal(HttpStatusCode.Created, regResp.StatusCode);
        var regJson = await regResp.Content.ReadFromJsonAsync<JsonElement>();
        var userId = regJson.GetProperty("user_id").GetGuid();

        // 3. Verify OTP & login
        var otp = _factory.Otps.LatestFor(email);
        var verifyResp = await client.PostAsJsonAsync("/api/auth/verify-otp", new { email, otp_code = otp });
        Assert.Equal(HttpStatusCode.OK, verifyResp.StatusCode);

        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new { email, password = "Password!1" });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var loginJson = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
        var guestJwt = loginJson.GetProperty("access_token").GetString()!;

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", guestJwt);

        // 4. Become-host fails with 422 until phone & avatar_url are set
        var incompleteBecomeHost = await client.PostAsync("/api/users/me/become-host", null);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, incompleteBecomeHost.StatusCode);

        // 5. Upload avatar via Media & complete profile via PUT /api/users/me
        var jpegBytes = CreateSampleJpeg(800, 600);
        using var avatarForm = new MultipartFormDataContent();
        var avatarContent = new ByteArrayContent(jpegBytes);
        avatarContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/jpeg");
        avatarForm.Add(avatarContent, "file", "avatar.jpg");
        avatarForm.Add(new StringContent("avatar"), "kind");

        var avatarResp = await client.PostAsync("/api/media/images", avatarForm);
        Assert.Equal(HttpStatusCode.Created, avatarResp.StatusCode);
        var avatarJson = await avatarResp.Content.ReadFromJsonAsync<JsonElement>();
        var avatarUrl = avatarJson.GetProperty("original_url").GetString()!;

        var updateMeResp = await client.PutAsJsonAsync("/api/users/me", new
        {
            phone = "+201001234567",
            avatar_url = avatarUrl
        });
        Assert.Equal(HttpStatusCode.OK, updateMeResp.StatusCode);

        // 6. Become host succeeds and returns fresh JWT containing "host"
        var becomeHostResp = await client.PostAsync("/api/users/me/become-host", null);
        Assert.Equal(HttpStatusCode.OK, becomeHostResp.StatusCode);
        var becomeHostJson = await becomeHostResp.Content.ReadFromJsonAsync<JsonElement>();
        var hostJwt = becomeHostJson.GetProperty("access_token").GetString()!;
        var roles = becomeHostJson.GetProperty("user").GetProperty("roles")
            .EnumerateArray().Select(r => r.GetString()).ToArray();
        Assert.Contains("guest", roles);
        Assert.Contains("host", roles);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hostJwt);

        // 7. Update host profile & fetch public host profile (first name only, no email/phone)
        var updateHostResp = await client.PutAsJsonAsync("/api/hosts/me", new
        {
            about = "Hosting in Zamalek",
            languages = new[] { "en", "ar" },
            response_time_hint = "within_hours"
        });
        Assert.Equal(HttpStatusCode.OK, updateHostResp.StatusCode);

        var publicHostResp = await client.GetAsync($"/api/hosts/{userId}");
        Assert.Equal(HttpStatusCode.OK, publicHostResp.StatusCode);
        var publicHostJson = await publicHostResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Nadia", publicHostJson.GetProperty("first_name").GetString());
        Assert.False(publicHostJson.TryGetProperty("email", out _));
        Assert.False(publicHostJson.TryGetProperty("phone", out _));

        // 8. Upload listing photo (creates thumbnail/medium/large variants)
        var listingId = Guid.NewGuid();
        using var photoForm = new MultipartFormDataContent();
        var photoContent = new ByteArrayContent(CreateSampleJpeg(2000, 1200));
        photoContent.Headers.ContentType = MediaTypeHeaderValue.Parse("image/jpeg");
        photoForm.Add(photoContent, "file", "living_room.jpg");
        photoForm.Add(new StringContent("Bright living room"), "caption");

        var photoResp = await client.PostAsync($"/api/host/listings/{listingId}/photos", photoForm);
        Assert.Equal(HttpStatusCode.Created, photoResp.StatusCode);
        var photoJson = await photoResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(photoJson.GetProperty("is_cover").GetBoolean());
        Assert.Equal(3, photoJson.GetProperty("variants").GetArrayLength());

        // 9. Notifications received (HostActivated in-app notification) & mark all as read
        var notifResp = await client.GetAsync("/api/notifications?unread=true");
        Assert.Equal(HttpStatusCode.OK, notifResp.StatusCode);
        var notifJson = await notifResp.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(notifJson.GetProperty("unread_count").GetInt32() >= 1);

        var readAllResp = await client.PutAsync("/api/notifications/read-all", null);
        Assert.Equal(HttpStatusCode.OK, readAllResp.StatusCode);
    }

    private static byte[] CreateSampleJpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Teal);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        return encoded.ToArray();
    }
}
