namespace PetManagementSystem.Services;

public sealed class PetGallerySyncException(string message, Exception? innerException = null)
    : Exception(message, innerException)
{
}

public sealed class PetGalleryAiClient(HttpClient httpClient) : IPetGalleryAiClient
{
    public Task RegisterImageAsync(
        int petId,
        string imageKey,
        CancellationToken cancellationToken = default)
    {
        var endpoint = $"/api/ai/gallery/pets/{petId}/images/{Uri.EscapeDataString(imageKey)}";
        return SendAsync(
            () => httpClient.PutAsync(endpoint, content: null, cancellationToken),
            cancellationToken);
    }

    public Task DeleteImageAsync(
        int petId,
        string imageKey,
        CancellationToken cancellationToken = default)
    {
        var endpoint = $"/api/ai/gallery/pets/{petId}/images/{Uri.EscapeDataString(imageKey)}";
        return SendAsync(
            () => httpClient.DeleteAsync(endpoint, cancellationToken),
            cancellationToken);
    }

    public Task DeletePetAsync(int petId, CancellationToken cancellationToken = default)
    {
        var endpoint = $"/api/ai/gallery/pets/{petId}";
        return SendAsync(
            () => httpClient.DeleteAsync(endpoint, cancellationToken),
            cancellationToken);
    }

    private static async Task SendAsync(
        Func<Task<HttpResponseMessage>> send,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await send();
            if (!response.IsSuccessStatusCode)
            {
                throw new PetGallerySyncException(
                    $"Không thể đồng bộ gallery với AI Service (HTTP {(int)response.StatusCode}).");
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new PetGallerySyncException("AI Service quá thời gian phản hồi khi đồng bộ gallery.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new PetGallerySyncException("Không thể kết nối AI Service để đồng bộ gallery.", ex);
        }
    }
}
