using RadimHub.Contracts;

internal sealed partial class LabProfile
{
    internal string Jobs()
    {
        var entries = _tasks.Snapshot.TakeLast(12).Reverse().Select(job =>
        {
            string state = job.State switch
            {
                WorkState.Running => "probíhá", WorkState.Canceled => "zrušena",
                WorkState.Failed => "selhala", _ => "dokončena"
            };
            // Only our local adapters supply presentation text. Never include a raw exception.
            string? detail = job.Name is "Ruční záloha" or "Obnovuji testovací data"
                ? _tasks.GetDetail(job.Id)?.Split('\n')[0].Trim() : null;
            return $"{job.Name}  •  úloha {state}" + (detail == null ? "" : $"  •  {detail}");
        }).ToArray();
        return "Úlohy této relace  •  posledních 12, nejnovější nahoře\n" +
            (entries.Length == 0 ? "Dosud žádné úlohy." : string.Join("\n", entries)) +
            "\nDokončení úlohy nedokládá úplnost dat. Externí přenos nebyl vyžádán.";
    }
}
