using System.Text.Json;

namespace Aldebaran.Desktop.Core;

public sealed class Preferences
{
    public string Motor {get;set;}="ChatGPT";
    public Dictionary<string,string> Models {get;set;}=new();
    public int Profile {get;set;}
    public string Microphone {get;set;}="";
    public int MicrophoneId {get;set;}=-1;
    public string Recognizer {get;set;}="Parakeet";
    public bool WakeName {get;set;}
    public bool Follow {get;set;}=true;
    public Dictionary<string,string> ProtectedKeys {get;set;}=new();

    public static Preferences Load(string path)
    {
        try{
            var data=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path));
            if(data?.Models!=null && data.ProtectedKeys!=null)return data;
        }catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){}
        return new();
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+".new";
        File.WriteAllText(temp,JsonSerializer.Serialize(this));
        File.Move(temp,path,true);
    }
}
