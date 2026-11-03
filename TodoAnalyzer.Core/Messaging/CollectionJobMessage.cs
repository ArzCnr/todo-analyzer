
namespace TodoAnalyzer.Core.Messaging
{
    public class CollectionJobMessage
    {
        //Api ile Worker arasındaki mesaj sözleşmesi. Yalnızca işin kimliği taşınır;
        //işin güncel durumu ICollectionJobStore (SQLite) üzerinden okunur.
        public string JobId { get; set; } = "";
    }
}
