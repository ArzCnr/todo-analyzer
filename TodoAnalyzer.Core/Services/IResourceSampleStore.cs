
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Services
{
    // Kaynak ölçümlerinin (ResourceSample) saklandığı depo.
    public interface IResourceSampleStore
    {
        // Yeni bir ölçüm satırı ekler.
        Task SaveAsync(
            ResourceSample sample,
            CancellationToken cancellationToken = default);
    }
}
