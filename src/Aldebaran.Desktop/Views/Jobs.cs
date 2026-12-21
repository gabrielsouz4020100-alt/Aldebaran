using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Security.Cryptography;
using System.Text.Json;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    public sealed class WorkItem
    {
        public string Title {get;set;}="";
        public string Goal {get;set;}="";
        public string State {get;set;}="Pausada";
        public string Notes {get;set;}="";
        public string Progress {get;set;}="";
        public override string ToString()=>State+" · "+Title;
    }
    readonly List<WorkItem> jobs=new();
    WorkItem? activeJob;
    static string JobPath=>Path.Combine(Path.GetDirectoryName(PrefPath)!,"tarefas.dat");
    bool updatingJobs,historyLocked;
    void InitJobs()
    {
        try{
            if(File.Exists(JobPath)){
                var data=ProtectedData.Unprotect(File.ReadAllBytes(JobPath),null,DataProtectionScope.CurrentUser);
                try{
                    var saved=JsonSerializer.Deserialize<List<WorkItem>>(data);
                    if(saved!=null)jobs.AddRange(saved.Take(20));
                }finally{CryptographicOperations.ZeroMemory(data);}
            }
            foreach(var job in jobs)if(job.State is "Em andamento" or "Na fila")job.State="Pausada";
            UpdateJobs(jobs.FirstOrDefault());
        }catch(Exception ex) when(ex is CryptographicException or JsonException or IOException or UnauthorizedAccessException){
            historyLocked=true;JobStatus.Text="Histórico indisponível. Arquivo preservado.";
        }
    }
    void SaveJobs()
    {
        if(historyLocked)return;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(JobPath)!);
            var data=JsonSerializer.SerializeToUtf8Bytes(jobs);
            try{
                File.WriteAllBytes(JobPath+".new",ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
                File.Move(JobPath+".new",JobPath,true);
            }finally{CryptographicOperations.ZeroMemory(data);}
        }catch(Exception ex) when(ex is CryptographicException or IOException or UnauthorizedAccessException){
            JobStatus.Text="Falha ao salvar tarefas.";
        }
    }
    void UpdateJobs(WorkItem? item){
        updatingJobs=true;
        JobList.ItemsSource=null;
        JobList.ItemsSource=jobs.ToArray();
        JobList.SelectedItem=item;
        updatingJobs=false;
        DisplayJob();
    }
    void DisplayJob(){
        if(updatingJobs)return;
        var job=JobList.SelectedItem as WorkItem;
        updatingJobs=true;
        JobNotes.Text=job?.Notes??"";
        JobTitle.Text=job?.Title??"";
        JobStatus.Text=job==null?"Sem tarefas":job.State+" · "+job.Progress;
        updatingJobs=false;
    }
    void JobSelected(object sender,SelectionChangedEventArgs e)=>DisplayJob();
    void EditJob(object sender,TextChangedEventArgs e){
        if(updatingJobs || JobList.SelectedItem is not WorkItem job)return;
        job.Notes=JobNotes.Text;
        job.Title=JobTitle.Text;
        SaveJobs();
    }
    void RemoveJob(object sender,RoutedEventArgs e){
        if(JobList.SelectedItem is not WorkItem job || job==activeJob || job.State=="Na fila")return;
        jobs.Remove(job);
        UpdateJobs(jobs.FirstOrDefault());
        SaveJobs();
    }
    void RestoreJob(object sender,RoutedEventArgs e){
        if(JobList.SelectedItem is not WorkItem job)return;
        var request=job.Goal;
        if(!string.IsNullOrWhiteSpace(job.Notes))request+="\nNotas do usuário: "+job.Notes;
        if(!string.IsNullOrWhiteSpace(job.Progress))request+="\nEtapa anterior: "+job.Progress+". Confira a tela antes de continuar e evite repetir ações.";
        if(live!=null)LiveInput.Text=request;
        else Prompt.Text=request;
        JobStatus.Text="Pedido recuperado. Revise o alvo e o texto antes de enviar.";
    }
    void SendLive(object sender,RoutedEventArgs e){
        var text=LiveInput.Text.Trim();
        if(live==null || text.Length==0 || dialog!=null)return;
        var correction=Conversation.Correct(text);
        if(Conversation.Interrupt(VoicePlanner.Clean(text))){InterruptTurn(sender,e);LiveInput.Text="";return;}
        if(correction!=text)InterruptTurn(sender,e);
        PrioritizeNavigation(correction);
        if(correction.Length>0 && live.Offer(correction))LiveInput.Text="";
        else LiveResult.Text="Confira o pedido ou aguarde espaço na fila.";
    }
    void ProgressJob(string status){
        if(activeJob==null)return;
        if(status.StartsWith("Interrompida") || status.StartsWith("Verificado") || status.StartsWith("Conferido")){
            activeJob.Progress=status;
            SaveJobs();
        }
        if(JobList.SelectedItem==activeJob)JobStatus.Text=status;
    }
    WorkItem RegisterJob(string goal)
    {
        var title=goal.Split('\n')[0].Trim();
        var job=new WorkItem{Goal=goal,Title=title[..Math.Min(title.Length,75)],State="Na fila"};
        jobs.Insert(0,job);
        if(jobs.Count>20)jobs.RemoveAt(jobs.Count-1);
        return job;
    }
    void Enqueued(string goal){
        var item=RegisterJob(goal);
        UpdateJobs(activeJob??item);SaveJobs();
    }
    void Discarded(string goal){
        var job=jobs.LastOrDefault(x=>x.State=="Na fila" && x.Goal==goal);
        if(job==null)return;
        job.State="Pausada";job.Progress="Saiu da fila sem executar";
        UpdateJobs(activeJob??job);SaveJobs();
    }
    async Task<string> Track(string goal,Func<Task<string>> run)
    {
        var job=jobs.LastOrDefault(x=>x.State=="Na fila" && x.Goal==goal)??RegisterJob(goal);
        job.State="Em andamento";
        activeJob=job;UpdateJobs(job);SaveJobs();
        try{
            var answer=await run();
            job.State=answer.Contains("\nPausada") || answer.Contains("\nNão ") || answer.Contains("\nInterrompido") || answer.StartsWith("Pausada") || answer.StartsWith("Interrompido") || answer.StartsWith("Não ") ||
                answer.StartsWith("Encontrei várias") || answer.StartsWith("Clique cancelado") || answer.EndsWith('?')?
                "Pausada":job.Progress.StartsWith("Conferido") || job.Progress.StartsWith("Verificado") && !job.Progress.Contains("Imagem")?"Concluída":"Respondida";
            return answer;
        }catch(OperationCanceledException){job.State="Pausada";throw;}
        catch{job.State="Revisar";throw;}
        finally{activeJob=null;UpdateJobs(job);SaveJobs();}
    }
}
