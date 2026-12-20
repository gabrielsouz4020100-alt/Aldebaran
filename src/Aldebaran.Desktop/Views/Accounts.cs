using Aldebaran.Desktop.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Aldebaran.Desktop.Views;

public sealed partial class MainWindow
{
    int SelectedProfile=>Math.Max(0,Profiles.SelectedIndex);
    int profileQuery;
    void RefreshModels(){
        GptChoices.ItemsSource=ChatGptClient.Models(SelectedProfile);
        GptChoices.SelectedIndex=0;
    }
    async Task CheckProfile(){
        int version=++profileQuery;
        AccountStatus.Text="Verificando…";
        try{
            var ok=await ChatGptClient.SignedIn(default,SelectedProfile);
            if(version==profileQuery)AccountStatus.Text=ok?"Conta conectada":"Entre com o ChatGPT";
        }catch{if(version==profileQuery)AccountStatus.Text="Codex indisponível";}
    }
    async void ProfileChanged(object sender,SelectionChangedEventArgs e){
        RefreshModels();
        if(Motor.SelectedItem is Provider {ChatGPT:true})await CheckProfile();
    }
    void AddProfile(object sender,RoutedEventArgs e){
        try{
            var index=Profiles.Items.Count;
            Directory.CreateDirectory(ChatGptClient.Home(index));
            Profiles.Items.Add($"Conta {index+1}");
            Profiles.SelectedIndex=index;
            ConnectAccount(sender,e);
        }catch{AccountStatus.Text="Não foi possível criar o perfil.";}
    }

    string[] available=[];
    int catalogQuery;
    void ResetCatalog(){
        catalogQuery++;
        available=[];
        Catalog.Text="";
        Catalog.ItemsSource=null;
        Catalog.Visibility=Visibility.Collapsed;
        CatalogStatus.Text="";
    }
    void ClearModels(object sender,RoutedEventArgs e){
        if(Catalog!=null)ResetCatalog();
    }
    async void LoadModels(object sender,RoutedEventArgs e){
        if(Motor.SelectedItem is not Provider p)return;
        ResetCatalog();
        var version=catalogQuery;
        CatalogStatus.Text="Consultando "+p.Name+"…";
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        try{
            var ids=await ModelCatalog.List(Http,p,p.GetKey(Key.Password),timeout.Token);
            if(version!=catalogQuery)return;
            available=ids;
            Catalog.ItemsSource=ids;
            CatalogStatus.Text=$"{ids.Length} modelos. Confira o suporte a chat e visão antes de usar.";
            if(ids.Length>0){
                Catalog.Visibility=Visibility.Visible;
                Catalog.Focus(FocusState.Programmatic);
                Catalog.IsSuggestionListOpen=true;
            }
        }catch(Exception ex){
            if(version==catalogQuery)CatalogStatus.Text=ex is InvalidOperationException?ex.Message:
                "Não foi possível consultar modelos. Confira a chave e a conexão.";
        }
    }
    void SearchModels(AutoSuggestBox sender,AutoSuggestBoxTextChangedEventArgs e){
        if(e.Reason==AutoSuggestionBoxTextChangeReason.UserInput)
            sender.ItemsSource=available.Where(id=>id.Contains(sender.Text.Trim(),StringComparison.OrdinalIgnoreCase)).ToArray();
    }
    void PickModel(AutoSuggestBox sender,AutoSuggestBoxSuggestionChosenEventArgs e){
        if(e.SelectedItem is string id)Model.Text=id;
    }
    void SubmitModel(AutoSuggestBox sender,AutoSuggestBoxQuerySubmittedEventArgs e){
        if(available.Contains(e.QueryText))Model.Text=e.QueryText;
    }
}
