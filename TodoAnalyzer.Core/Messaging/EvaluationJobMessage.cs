
namespace TodoAnalyzer.Core.Messaging
{
    public class EvaluationJobMessage
    {
        //Api ile Worker arasındaki değerlendirme mesajı. Yalnızca işin kimliği taşınır;
        //işin durumu ve ilerlemesi IEvaluationJobStore üzerinden okunur.
        public string JobId { get; set; } = "";
    }
}
