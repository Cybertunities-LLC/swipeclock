using Google.Apis.Auth.OAuth2;

public static class GoogleCloudCredentialHelper
{
    public static async Task<GoogleCredential> GetCredentialAsync()
    {
        string credentialsJson =
            await OnePasswordHelper.GetDocumentAsync(
                "Swipeclock Migration - RMS Google API Key",
                "Private");

        return CredentialFactory
            .FromJson<ServiceAccountCredential>(credentialsJson)
            .ToGoogleCredential();
    }
}