using Aldebaran.Desktop.Core;
using System.Text.Json;
using System.Net.Http.Json;
if(args is ["--metrics",var file]){
    var catalog=new HashSet<string>{"calculadora","chatgpt","brave","bloco de notas","visual studio code","obsidian","microsoft edge","explorador de arquivos","claude","gemini","slack","maestri","openbot","opencode","ferramenta de captura"};
    foreach(var group in File.ReadLines(file).Select(l=>l.Split('\t')).GroupBy(row=>row[0])){
        int correct=0,wrong=0,negative=0,falseLaunch=0,total=0;
        foreach(var row in group){
            string? action=null;
            try{
                var resolved=new Conversation().Resolve(row[5]);
                var app=VoicePlanner.AppRequest(resolved);
                if(app!=null && catalog.Contains(app)){
                    VoicePlanner.Check(new Step("open","Abrir",text:app),resolved);
                    action=app;
                }
            }catch(InvalidDataException){}
            if(row[2]=="-"){negative++;if(action!=null)falseLaunch++;}
            else{total++;if(action==row[2])correct++;else if(action!=null)wrong++;}
        }
        Console.WriteLine($"{group.Key} correct={correct}/{total} wrong={wrong} false={falseLaunch}/{negative}");
        if(wrong+falseLaunch>0)Environment.ExitCode=1;
    }
    return;
}
if(args is ["--account",var modelName]){
    var account=new Config(Provider.All.Single(x=>x.ChatGPT),modelName,"",true,false,false,false);
    Console.WriteLine("Login ChatGPT: "+await ChatGptClient.SignedIn(default));
    using var client=new HttpClient();
    var step=await VoicePlanner.Plan(new Connector(client),account,"Calcule 23 vezes 17",default);
    Console.WriteLine(step.action+" "+step.text);
    if(step.action!="calculator" || step.text!="23*17") Environment.ExitCode=1;
    return;
}
if(args is ["--speech",var speech]){
    var provider=Provider.All.Single(x=>x.Name=="FreeLLMAPI");
    var cfg=new Config(provider,"auto:fast",provider.GetKey(""),true,false,false,false);
    using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(25)};
    var connector=new Connector(http);
    var plan=await VoicePlanner.Plan(connector,cfg,speech,default);
    Console.WriteLine($"{connector.Route}: {plan.action} {plan.text}");
    return;
}
if(args is ["--task",var fixturePath]){
    var p=Provider.All.Single(x=>x.Name=="FreeLLMAPI");
    var cfg=new Config(p,"auto",p.GetKey(""),true,true,true,false);
    using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false});
    var ai=new Connector(http);
    var desk=new Desk(new Frame(Convert.ToBase64String(File.ReadAllBytes(fixturePath)),400,240,0,0,400,240));
    bool hit=false;
    var engine=new TaskEngine(ai,desk,(s,_)=>{
        Console.WriteLine($"{ai.Route}: {s.action} ({s.x},{s.y})");
        hit=s.action=="click" && s.x>=260 && s.x<=340 && s.y>=40 && s.y<=120;
        return Task.FromResult(false);
    },Console.WriteLine);
    await engine.Run(cfg,"Clique no centro do quadrado vermelho.",default);
    if(!hit || desk.Actions!=0) Environment.ExitCode=1;
    return;
}
if(args is ["--vision",var router,var model,var fixture]){
    var provider=Provider.All.Single(x=>x.Router && x.Name==router);
    var config=new Config(provider,model,provider.GetKey(""),true,true,true,false);
    using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false});
    var connector=new Connector(client);
    var sample=new Frame(Convert.ToBase64String(File.ReadAllBytes(fixture)),400,240,0,0,400,240);
    var step=await connector.Plan(config,"Imagem 400x240. Localize o centro do único quadrado vermelho em pixels desde o canto superior esquerdo. Retorne apenas JSON: {\"action\":\"click\",\"x\":0,\"y\":0,\"message\":\"centro\"} substituindo zeros pelas coordenadas.",sample,default);
    SecuritySupervisor.Validate(config,step,sample);
    Console.WriteLine($"{connector.Route}: {step.action} ({step.x},{step.y})");
    if(step.action!="click" || !(step.x>=260 && step.x<=340 && step.y>=40 && step.y<=120)) Environment.ExitCode=1;
    return;
}
var f=new Frame("YWJj",100,100,0,0,100,100);
var c=new Config(Provider.All.Single(x=>x.Name=="Ollama"),"test","",false,true,true,true);
void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("OK "+name);}
var memory=new Conversation();
Check(new Conversation().Resolve("Abra o clô de cude.")=="abra claude code","Parakeet PT-BR Claude Code");
Check(AppCommands.Match(VoicePlanner.Clean("Não abra o clô de cude."))==null,"negação Parakeet");
Check(new Conversation().Resolve("Vá para baixo")=="role para baixo","rolagem antes de janela");
foreach(var command in new[]{"Abra o breve.", "Abra o navegador Brive.", "Abrir o Bravi."})
    Check(new Conversation().Resolve(command)=="abra brave","Brave na chamada");
var chooseApp=new Conversation();
chooseApp.Remember("Listar aplicativos.","Calculadora, Brave");
Check(chooseApp.Resolve("Breve.")=="abra brave" && chooseApp.Resolve("Breve.")!="abra brave","seleção após a lista, uma vez");
Check(new Conversation().Resolve("Não abra o breve.")!="abra brave","Brave negado");
Check(new Conversation(WindowIntent.BrowserFor("BraveHTML")).Resolve("Abra o navegador.")=="abra brave","respeita navegador padrão");
Check(WindowIntent.BrowserFor("outro")==null,"não inventa navegador padrão");
foreach(var phrase in new[]{"ChatGPT, brave","Chat še piti bravi.","Vá para o ChatGPT no Brave"})
    Check(new Conversation().Resolve(phrase)=="mude para chatgpt brave","janela ChatGPT no Brave");
Check(WindowIntent.Matches("chatgpt brave",[("ChatGPT","ChatGPT"),("ChatGPT - Brave","chrome"),("ChatGPT - Brave","brave")]).SequenceEqual([2]),"restringe ao processo Brave");
Check(new Conversation().Resolve("Digite ChatGPT Brave")=="Digite ChatGPT Brave","ditado preservado");
Check(new Conversation().Resolve("Brave.")=="mude para brave","nome isolado apenas retoma");
Check(WindowIntent.Request("Vai pra janela do Brave")=="brave","janela com artigo");
Check(WindowIntent.Request("Volte pro Codex")=="codex","retorno por nome");
Check(WindowIntent.Request("não vá para a janela do Brave")==null && WindowIntent.Request("digite mude para o Brave")==null,"não executar negação ou ditado");
Check(WindowIntent.Matches("brave",[("Brave - Edge","msedge"),("Lua","brave")]).SequenceEqual([1]),"processo real vence título");
Check(WindowIntent.Matches("sol",[("Sol - Brave","brave"),("Sol - Chrome","chrome")]).Length==2,"janela ambígua");
Check(WindowIntent.Matches("sol",[("Sol","brave"),("Sol - Chrome","chrome")]).SequenceEqual([0]),"título exato");
Check(WindowIntent.Filler(VoicePlanner.Clean("Mm-hmm.")) && !WindowIntent.Filler("aham abra o brave"),"ignora ruído isolado");
Check(BrowserTab.Request(new Conversation().Resolve("Abra a aba Lua"))=="lua","abrir aba sem lançar app");
Check(Conversation.Split("Vá para a aba Lua e clique no botão Testar").Length==2,"navegação seguida de clique");
Check(BrowserTab.Request(new Conversation().Resolve("Mude para a aba do GitHub"))=="github","aba por título");
Check(BrowserTab.Unique("git",["GitHub","Git - documentação"])==1,"aba por palavra inteira");
Check(BrowserTab.Unique("github",["GitHub A","GitHub B"])==-2,"abas ambíguas");
Check(BrowserTab.Request("não troque para a aba GitHub")==null && BrowserTab.Request("digite mude para a aba GitHub")==null,"aba negada e ditado");
Check(LocalButton.Parse("Clique em Testar")==("testar",true),"botão por nome curto");
var focusMemory=new Conversation();
focusMemory.Remember("mude para o Brave","Janela selecionada · Brave");
Check(focusMemory.Resolve("minimize ele")=="minimize brave","referência à janela escolhida");
Check(LocalButton.Parse("Onde fica o botão Salvar?")==("salvar",false),"apontar sem clicar");
Check(LocalButton.Parse("Clique no botão Abrir") == ("abrir",true),"botão exato");
Check(LocalButton.Parse("Não clique no botão Abrir")==null && LocalButton.Parse("Digite clique no botão Salvar")==null,"ignorar botão negado ou ditado");
Check(memory.TryTeach("Quando eu disser contas, abra a Calculadora",["Calculadora"],out _) && memory.Resolve("abre contas")=="abra calculadora","aprendizado na chamada");
Check(memory.Resolve("contas")=="contas" && memory.Resolve("não abra contas")=="não abra contas","exige verbo e preserva negação");
memory.TryTeach("Quando eu disser teste abra o terminal",["Terminal"],out _);
Check(memory.Resolve("abra teste")=="abra teste","sem atalhos para terminal");
memory.TryTeach("Quando eu disser Brave abra a calculadora",["Brave","Calculadora"],out _);
Check(memory.Resolve("abra brave")=="abra brave","não substituir aplicativo");
memory.TryTeach("esquecer atalhos de voz",[],out _);
Check(memory.Resolve("abra contas")!="abra calculadora","esquece apelido");
foreach(var spoken in new[]{"Abrir CloudCode","Abri CloshCode.","Abra o Claude Code","Pode abrir o ClaudeCode pra mim?"})
    Check(memory.Resolve(spoken)=="abra claude code","Claude Code local");
foreach(var spoken in new[]{"Não abra Claude Code","Abra o Claude","Abra o OpenCode","Digite abra o Claude Code","Abra Claude Code com argumentos","Abra o código"})
    Check(memory.Resolve(spoken)!="abra claude code","sem abrir Claude Code indevidamente");
Check(Conversation.Interrupt("aldebaran cancela por favor"),"cancelamento cortês");
Check(!Conversation.Interrupt("cancela o alarme"),"preservar complemento");
foreach(var phrase in new[]{"Abrir calculador","Abre o calculator","Abre a calculadoura","Por favor, inicie a calculadora","Abram calculadores","pode abrir a calculadra pra mim?"})
    Check(memory.Resolve(phrase)=="abra calculadora","variante de calculadora");
foreach(var bad in new[]{"calculator","abra calc ou brave","nao abra calculadora","digite abrir calculator","abre terminal","abra calculadora e apague","abrir calculadora 2","abre camera","abra calculadora mais 2","abra cal","abrir brava","abre calculadora sem abrir"})
    Check(AppCommands.Match(bad)==null,"sem aproximação indevida");
Check(memory.Resolve("Abra o VS Code")=="abra visual studio code","VS Code");
Check(memory.Resolve("Abrir explorador")=="abra explorador de arquivos","Explorer");
foreach(var phrase in new[]{"Agora, abra o ChatGPT","Abre o chat PT.","Abra o Chat G P T"})
    Check(memory.Resolve(phrase)=="abra chatgpt","ChatGPT local");
Check(memory.Resolve("Então, vamos fazer o seguinte, abre o Brave.")=="abra brave","introdução informal");
Check(memory.Resolve("Não abra o Chat PT")=="Não abra o Chat PT","negação preservada");
Check(memory.Resolve("Digite agora abra o chat PT")=="Digite agora abra o chat PT","ditado preservado");
Check(memory.Resolve("Abra um navegador, Brave.")=="abra brave","navegador pelo nome");
Check(memory.Resolve("Abre pra mim o Chrome")=="abra google chrome","aplicativo informal");
Check(memory.Resolve("Quanto que dá cinco vezes oito?")=="5*8","conta informal");
Check(memory.Resolve("Desce mais um pouco")=="role para baixo","rolagem natural");
Check(Conversation.Split("Abra a calculadora e multiplique trinta e cinco por doze").Single()=="35*12","evita abrir duas calculadoras");
Check(ChatGptClient.Home(1)!=ChatGptClient.Home(2) && ChatGptClient.Home(0)!=ChatGptClient.Home(1),"perfis separados");
foreach(var api in Provider.All.Where(x=>x.Remote && !x.ChatGPT)){
    using var catalogHttp=new HttpClient(new CatalogHandler(api));
    var models=await ModelCatalog.List(catalogHttp,api,"teste",default);
    Check(models.SequenceEqual(new[]{"a","z"}),"catálogo "+api.Name);
    foreach(string invalid in new[]{"","negada"}){
        try{await ModelCatalog.List(catalogHttp,api,invalid,default);throw new Exception("chave aceita");}
        catch(InvalidOperationException){Check(true,"recusa no catálogo "+api.Name);}
    }
}
Check(memory.Resolve("Teria como você abrir o Brave pra mim, por favor?")=="abra brave","pedido com cortesia");
Check(memory.Resolve("Preciso fazer uma anotação")=="abra bloco de notas","intenção de anotar");
Check(Conversation.Split("Abre o Brave e minimiza ele").Length==2,"sequência informal");
Check(Conversation.Split("Digite abra o Brave e minimize ele").Length==1,"ditado não dispara sequência");
Check(Conversation.Interrupt("cancela isso"),"cancelamento informal");
Check(memory.Resolve("Eu queria que você abrisse o bloco de notas pra mim.")=="abra bloco de notas","pedido indireto");
Check(memory.Resolve("Eu preciso ver meus downloads")=="abra downloads","pasta implícita");
try{memory.Resolve("Quero abrir o navegador");throw new Exception("navegador incerto");}catch(InvalidDataException){}
Check(memory.Resolve("O Brave")=="abra brave","resposta ao esclarecimento");
Check(memory.Resolve("Quanto dá trinta e cinco vezes doze?")=="35*12","numerais por extenso");
Check(memory.Resolve("Você poderia minimizar o Aldebaran?")=="minimize o aldebaran","pedido natural de janela");
Check(Conversation.Split("Abra o Brave e depois minimize ele").Length==2,"sequência");
Check(Conversation.Split("Não abra o Brave e depois minimize ele").Length==1,"não dividir negação");
Check(memory.Resolve("Não abra o Brave")=="Não abra o Brave","não inferir abertura negada");
memory.Remember("abra brave","Solicitei a abertura de Brave.");
Check(memory.Resolve("agora minimize ele")=="minimize brave","referência ao aplicativo");
memory.Remember("35*12","35*12 = 420");
Check(memory.Resolve("E agora divide isso por dois")=="420/2","referência ao resultado");
Check(Conversation.Correct("Não, quis dizer 3 mais 9")=="3 mais 9","correção");
var call=new CallSession();
var first=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var ran=new List<string>();
var process=call.Consume(async (cmd,cancel)=>{
    ran.Add(cmd);
    if(cmd=="lento"){first.SetResult();await Task.Delay(10000,cancel);}
    else done.SetResult();
},_=>{},default);
call.Offer("lento");
await first.Task.WaitAsync(TimeSpan.FromSeconds(2));
call.Offer("descartar");
call.Interrupt();
call.Offer("substituto");
await done.Task.WaitAsync(TimeSpan.FromSeconds(2));
call.Complete();
await process;
Check(ran.SequenceEqual(new[]{"lento","substituto"}),"interrupção e descarte da fila");
Check(VoicePlanner.AppRequest("Abri o Brave.")=="brave","Brave por voz");
Check(VoicePlanner.AppRequest("Abra o Bloco de Notas, por favor.")=="bloco de notas","nome composto");
Check(VoicePlanner.AppRequest("Abra a calculadora e faça a conta 55 vezes 21")==null,"conta com abertura");
Check(VoicePlanner.Stop("Parar de ouvir!"),"parada por voz");
Check(VoicePlanner.Stop("Pare de ouvir."),"estancar por voz");
Check(VoicePlanner.Arithmetic("Abra a calculadora e multiplique 35x12.")=="35*12","rota local 35x12");
Check(VoicePlanner.Arithmetic("Calcule 52 mais 90.")=="52+90","soma direta");
Check(VoicePlanner.Arithmetic("18 dividido por 3")=="18/3","divisão direta");
Check(VoicePlanner.Arithmetic("Não calcule 1 mais 2")==null,"negação");
Check(VoicePlanner.Arithmetic("7,5 mais 2")==null,"decimal ambíguo");
Check(VoicePlanner.Visual("O que está escrito nesta janela?"),"contexto visual");
Check(!VoicePlanner.Visual("Quanto é dois mais dois?"),"sem imagem para cálculo");
VoicePlanner.Check(new Step("calculator","calcular",text:"35*12"),"multiplique 35 por 12");
foreach(var sample in new []{"35*11","35+12","35*12;cmd"}){
    try{VoicePlanner.Check(new Step("calculator","calcular",text:sample),"35 vezes 12");throw new Exception(sample);}
    catch(InvalidDataException){Check(true,"recusa "+sample);}
}
void Deny(Config config, Step step,string name){
    try{SecuritySupervisor.Validate(config,step,f);}catch(Exception e) when(e is InvalidDataException or InvalidOperationException){Check(true,name);return;}
    throw new Exception(name);
}
var click=new Step("click","teste",15,10);
Deny(c with{Mouse=false},click,"mouse");
Deny(c with{Screen=false},click,"captura");
Deny(c with{Keyboard=false},new("type","teste",text:"oi"),"teclado");
Deny(c,click with{x=100},"limites");
Deny(c,new("type","teste",text:"oi\n"),"enter");
Deny(c,new("exec","teste"),"ação desconhecida");
foreach(var remote in Provider.All.Where(x=>x.Remote)){
    Deny(c with{Provider=remote,Key="test"},click,"transmissão "+remote.Name);
    if(!remote.ChatGPT) Deny(c with{Provider=remote,External=true},click,"chave ausente "+remote.Name);
    else SecuritySupervisor.Check(c with{Provider=remote,External=true});
}
foreach(var p in Provider.All.Where(p=>!p.ChatGPT)){
    var fake=new Fake(p);
    var ai=new Connector(new HttpClient(fake));
    var cfg=c with{Provider=p,Key="test",External=true};
    var desk=new Desk(f);
    var engine=new TaskEngine(ai,desk,(_,_)=>Task.FromResult(true),_=>{});
    Check(await engine.Run(cfg,"teste",default)=="fim" && desk.Actions==1 && desk.Captures==2,p.Name);
    fake.Count=0;
    var refusal=new TaskEngine(ai,desk,(_,_)=>Task.FromResult(false),_=>{});
    await refusal.Run(cfg,"teste",default);
    Check(desk.Actions==1,"recusa");
    using var stop=new CancellationTokenSource();
    fake.Count=0;
    var cancel=new TaskEngine(ai,desk,(_,_)=>{stop.Cancel();return Task.FromResult(true);},_=>{});
    try{await cancel.Run(cfg,"teste",stop.Token);throw new Exception();}catch(OperationCanceledException){Check(desk.Actions==1,"parada");}
}
Deny(c with{Mouse=false},new("scroll","teste",text:"down"),"rolagem sem permissão");
Deny(c,new("scroll","teste",text:"left"),"direção inválida");
Deny(c,new("mark","teste",-1,6),"anotação fora da janela");
SecuritySupervisor.Validate(c with{Mouse=false},new("mark","teste",7,6),f);
var unchanged=new ProbeDesk(f);
var probe=new Scripted([click,new("answer","sucesso indevido")]);
var paused=await new TaskEngine(probe,unchanged,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"teste",default);
Check(paused.StartsWith("Pausada") && unchanged.Actions==1 && probe.Index==1,"sem efeito não declara sucesso nem repete");
var changed=new ProbeDesk(f){Change=true};
var adapt=new Scripted([new("scroll","rolar",text:"down"),click,new("answer","verificado")]);
var verified=await new TaskEngine(adapt,changed,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"teste",default);
Check(verified=="verificado" && changed.Actions==2 && adapt.Images.Distinct().Count()==3,"observar, rolar, reavaliar, clicar e verificar");
var again=new Scripted([click,click]);
var repeated=new ProbeDesk(f){Change=true};
Check((await new TaskEngine(again,repeated,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"teste",default)).StartsWith("Pausada") && repeated.Actions==1,"bloqueia repetição");
var shifted=new ProbeDesk(f){Move=true};
Check((await new TaskEngine(new Scripted([click]),shifted,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"teste",default)).StartsWith("Pausada"),"janela deslocada");
var lost=new ProbeDesk(f){LoseFocus=true};
try{await new TaskEngine(new Scripted([click]),lost,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"teste",default);throw new Exception("foco");}
catch(InvalidOperationException){Check(lost.Actions==0,"perda de foco antes da ação");}
var preferencePath=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
try{
    var pref=new Preferences{Motor="NVIDIA NIM",Follow=false,Profile=1,Recognizer="Whisper",Microphone="USB"};
    pref.Models[pref.Motor]="modelo";pref.Save(preferencePath);
    var restored=Preferences.Load(preferencePath);
    Check(restored.Models["NVIDIA NIM"]=="modelo" && !restored.Follow && restored.Microphone=="USB" && restored.Profile==1 && restored.Recognizer=="Whisper","preferências ao reabrir");
    File.WriteAllText(preferencePath,"{");
    Check(Preferences.Load(preferencePath).Motor=="ChatGPT","preferências incompletas");
}finally{File.Delete(preferencePath);}
var monitor=f with{Left=-1920,Top=-800,OriginalWidth=1920,OriginalHeight=1080};
Check(Gesture.Pixel(monitor,50,50)==(-960,-260),"coordenadas negativas em monitor secundário");
Deny(c,new("key","teste",text:"enter"),"tecla de envio bloqueada");
Deny(c,new("drag","teste",1,1,x2:100,y2:0),"arrasto fora da imagem");
Deny(c with{Mouse=false},new("drag","teste",1,1,x2:50,y2:30),"arrasto sem permissão");
var held=new List<bool>();
using(var cancelDrag=new CancellationTokenSource()){
    try{
        await Gesture.Drag((0,0),(50,50),(x,y)=>{if(x>0)cancelDrag.Cancel();},held.Add,()=>{},cancelDrag.Token);
        throw new Exception("arrasto não parou");
    }catch(OperationCanceledException){Check(held.SequenceEqual([true,false]),"solta mouse ao interromper");}
}
held.Clear();
try{
    await Gesture.Drag((0,0),(50,50),(x,y)=>{if(x>0)throw new InvalidOperationException();},held.Add,()=>{},default);
    throw new Exception("falha não propagada");
}catch(InvalidOperationException){Check(held.SequenceEqual([true,false]),"solta mouse após falha parcial");}
var delayDesk=new ProbeDesk(f){Change=true,Lag=2};
var delayResult=await new TaskEngine(new Scripted([click,new("answer","fim")]),delayDesk,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"teste",default);
Check(delayResult=="fim" && delayDesk.Actions==1 && delayDesk.Captures==4,"espera o efeito atrasado sem repetir");
var dragDesk=new ProbeDesk(f);
var badDrag=await new TaskEngine(new Scripted([new("drag","teste",10,10,x2:20,y2:20)]),dragDesk,(_,_)=>Task.FromResult(true),_=>{}).Run(c,"leia a tela",default);
Check(badDrag.StartsWith("Pausada") && dragDesk.Actions==0,"imagem não autoriza arrasto");
var queued=new CallSession();
var changes=new List<string>();
queued.Queued+=s=>changes.Add("+"+s);
queued.Discarded+=s=>changes.Add("-"+s);
queued.Offer("um");queued.Offer("dois");queued.Interrupt();
Check(changes.SequenceEqual(["+um","+dois","-um","-dois"]),"fila e interrupção refletidas nas tarefas");
var gate=new VoiceGate();
foreach(var phrase in new[]{"Abrir o breve.","Abrir o brev.","Tá, abre o breve."})
    Check(gate.Accept(phrase,false,1).Command=="abra brave","alias de voz Brave");
foreach(var phrase in new[]{"Tá, abre o brand.","Adre-lo, Brave.","Ta, abriu, Brave.","Abro o brand."}){
    Check(gate.Accept(phrase,false,5).Command==null,"ambiguidade fica local");
    Check(gate.Accept("confirmar Brave",false,100).Command=="abra brave","confirmação nominal");
    Check(gate.Accept("confirmar Brave",false,110).Command==null,"confirmação de uso único");
}
gate.Accept("Abra o Brand",false,0);
Check(gate.Accept("confirmar Brave",false,10001).Command==null,"expiração");
gate.Accept("Abra o Brand",false,0);
Check(gate.Accept("sim",false,150).Command==null,"sim não confirma nome");
foreach(var phrase in new[]{"Alexa, abra o Brave","ChatGPT, leia a tela","Siri, veja isso","Isso aqui é legal"})
    Check(gate.Accept(phrase,false,200).Command==null,"fala paralela ignorada");
Check(gate.Accept("ChatGPT, Brave",false,100).Command!=null,"seleção de janela preservada");
Check(gate.Accept("Leia a tela",true,50).Command==null,"modo dirigido");
Check(gate.Accept("Aldebaran, leia a tela",true,100).Command=="leia a tela","ativação");
Check(gate.Accept("cancelar",true,100).Command=="cancelar","cancelar sem ativação");
Check(gate.Accept("Não abra o Brave",false,100).Command=="Não abra o Brave","negação preservada");
Check(gate.Accept("Digite abrir o Brave",false,100).Command=="Digite abrir o Brave","ditado preservado");
gate.Deny();
gate.Accept("leia a tela",false,200);
Check(gate.SharingPaused,"recusa persiste na chamada");
gate.Accept("retomar compartilhamento",false,250);
Check(gate.SharingPaused,"sem reativação incidental");
Check(gate.Accept("Aldebaran, retomar compartilhamento",true,300).Command==null && !gate.SharingPaused,"reativar só permite nova pergunta");
foreach(var phrase in new[]{"próxima aba","vá para a próxima guia","mude pra aba seguinte"})
    Check(BrowserTab.Relative(new Conversation().Resolve(phrase))=="next",phrase);
Check(BrowserTab.Relative("volte para a aba anterior")=="previous","aba anterior");
Check(BrowserTab.Relative(new Conversation().Resolve("abra uma nova aba"))=="new","nova aba");
Check(BrowserTab.Unique("AzUL",["Teste Azul"])==0,"comparação de aba sem caixa");
Check(BrowserTab.Search("Pesquise no Google por São Paulo.")=="São Paulo","preserva consulta");
Check(BrowserTab.Search("busque a estrela Aldebaran no navegador")=="a estrela Aldebaran","busca no navegador");
Check(Conversation.Split("Abre o Brave e pesquisa estrela Aldebaran").Length==2,"abre e pesquisa");
foreach(var phrase in new[]{"não abra nova aba","digite próxima aba","nunca pesquise isso","pesquise minha senha","pesquise nesta página"})
    Check(BrowserTab.Search(phrase)==null && BrowserTab.Relative(phrase)==null,phrase);
Check(Conversation.Split("No Brave, clique no link Notícias").SequenceEqual(["abra brave","clique no link Notícias"]),"destino antes do clique");
Check(Conversation.Split("Na aba Lua, clique no botão Testar").SequenceEqual(["mude para a aba lua","clique no botão Testar"]),"destino por aba");
Check(Conversation.Split("Abra o Bloco de Notas e digite A e B").SequenceEqual(["Abra o Bloco de Notas","digite A e B"]),"preserva complemento do ditado");
Check(Conversation.Split("Na aba Lua, não clique em Testar").Length==1,"sem sequência negada");
Check(Conversation.Split("Digite no Brave, clique no botão Testar").Length==1,"nunca interpretar ditado");
Check(LocalButton.Parse("clique no link Notícias")==("noticias",true),"link por nome");
Check(LocalButton.Parse("clique no campo Nome")==("nome",true),"campo por nome");
Check(LocalButton.Parse(new Conversation().Resolve("Abra o menu Arquivo"))==("arquivo",true),"menu em vez de aplicativo");
Check(LocalButton.Parse("Não clique na opção Salvar")==null,"negação de opção");
Check(BrowserTab.Relative("Volte para aba anterior.")=="previous","aba anterior sem artigo");
VoicePlanner.Check(new Step("inspect","verificar"),"compare as opções");
try{VoicePlanner.Check(new Step("inspect","verificar"),"boa tarde");throw new Exception("inspeção indevida");}catch(InvalidDataException){}
Check(true,"não pedir imagem por saudação");
Check(gate.Accept("Fique no botão Verificar.",false,500).Command==null,"verbo de clique incerto");
Check(LocalButton.Fill("Preencha o campo Nome com João Silva")==("nome","João Silva"),"ditado com acentos no campo certo");
foreach(var denied in new[]{"não preencha o campo nome com Orion","preencha o campo senha com segredo","preencha o campo nome com João e clique em Enviar","preencha o campo nome com meu nome"})
    Check(LocalButton.Fill(denied)==null,"não preencher automaticamente");
foreach(var phrase in new[]{"Troque de aba.","muda de guia","passa pra próxima aba","clique na próxima guia"})
    Check(BrowserTab.Relative(new Conversation().Resolve(phrase))=="next",phrase);
foreach(var phrase in new[]{"Clique no bota nova guia.", "clique no botão nova guia","clica na nova aba"})
    Check(BrowserTab.Relative(new Conversation().Resolve(phrase))=="new",phrase);
Check(BrowserTab.Relative("volte uma aba")=="previous","voltar uma aba");
foreach(var phrase in new[]{"Clique no WhatsApp.","Clique no Vhatsap.","Clica no Whats App."})
    Check(BrowserTab.ClickTitle(new Conversation().Resolve(phrase))=="whatsapp",phrase);
Check(BrowserTab.Request(new Conversation().Resolve("Clique na aba do VNATSEP."))=="whatsapp","aba por variante do reconhecimento");
Check(gate.Accept("Tritano David.",false,501).Command==null,"não inferir ações de fala irreconhecível");
foreach(var phrase in new[]{"Não clique no Vhatzep.","Digite clique no WhatsApp","clique no WhatsApp ou Gmail","clique no botão WhatsApp","não mude de aba","clique no link WhatsApp"})
    Check(BrowserTab.ClickTitle(phrase)==null && BrowserTab.Relative(phrase)==null && BrowserTab.Request(phrase)==null,phrase);
foreach(var phrase in new[]{"Selecione o Kingdom.","Selecione Kingdom","Clique no anime Kingdom","selecione o anime Kingdom","escolha o título Kingdom"})
    Check(LocalButton.Parse(new Conversation().Resolve(phrase))==("kingdom",true),phrase);
foreach(var phrase in new[]{"Não selecione o anime","selecione tudo","selecione o Kingdom ou outra coisa","digite selecione Kingdom","selecione a aba do WhatsApp"})
    Check(LocalButton.Parse(phrase)==null,phrase);
foreach(var phrase in new[]{"It's","I spent.","Simple.","Also fagazine."})
    Check(gate.Accept(phrase,false,600).Command==null,"ignorar fragmento "+phrase);
Check(gate.Accept("Abra o brief.",false,700).Command=="abra brave","variante fonética de Brave");
Check(gate.Accept("Digite simple.",false,800).Command=="Digite simple.","preserva texto ditado");
Check(LocalButton.AlternateLink("Selecione o Kingdon","kingdon")=="kingdom","variante nasal apenas para seleção");
Check(LocalButton.AlternateLink("Clique no botão Kingdon","kingdon")==null,"sem aproximação para botões");
Check(LocalButton.AlternateLink("Selecione o som","som")==null,"sem aproximação para nomes curtos");
foreach(var phrase in new[]{"It makes it","Yeah, we're still."})
    Check(gate.Accept(phrase,false,900).Command==null,"ruído em inglês");
var destination=new Uri("https://www.example.org/series/123/kingdom");
Check(SecuritySupervisor.NavigationLink("Kingdom",destination.AbsoluteUri),"navegação por título");
Check(SecuritySupervisor.Arrived(destination,"example.org/series/123/kingdom/"),"endereço abreviado do navegador");
foreach(var address in new[]{"example.org/series/123/kingdom-2","example.org.evil.test/series/123/kingdom","http://example.org/series/123/kingdom","example.org/series/123/kingdom?x=1"})
    Check(!SecuritySupervisor.Arrived(destination,address),"destino incorreto "+address);
foreach(var address in new[]{"javascript:alert(1)","file:///example","https://x.test/%64elete","https://x.test/cart","https://x.test/pay","https://a@x.test/series"})
    Check(!SecuritySupervisor.NavigationLink("Abrir",address),"não acionar "+address);
foreach(var label in new[]{"Enviar","Comprar agora","Excluir","Assinar","Adicionar à lista","Confirmar"})
    Check(!SecuritySupervisor.NavigationLink(label,destination.AbsoluteUri) && !SecuritySupervisor.NavigationButton(label),label);
var opts=new VoiceGate();
var vc=new Config(Provider.All.First(p=>p.ChatGPT),"padrão","",true,true,true,false,0);
Check(!opts.CanShare(vc,true),"visão direta exige escolha na chamada");
opts.ShareVisualRequests=true;
Check(opts.CanShare(vc,true),"visão na chamada sem repetição do diálogo");
Check(!opts.CanShare(vc,false) && !opts.CanShare(vc with{Provider=Provider.All.First(p=>!p.ChatGPT)},true),"visão pausada ou outro provedor");
opts.Deny();
Check(!opts.CanShare(vc,true) && !new VoiceGate().CanShare(vc,true),"pausa ou nova chamada");
Check(gate.Accept("pausar compartilhamento",true,999).Command==null && gate.SharingPaused,"interromper envio sem vocativo");
Check(gate.Accept("Aldebaran, retomar compartilhamento",true,1000).Command==null && !gate.SharingPaused,"retomar envio");
foreach(var phrase in new[]{"Clique na conversa Orion","Selecione a conversa com Orion","Abra o chat do Orion","Entre no grupo Orion"})
    Check(LocalButton.ChatRequest(new Conversation().Resolve(phrase))=="orion",phrase);
foreach(var phrase in new[]{"Digite clique na conversa Orion","Não selecione a conversa Orion","Mande mensagem para Orion","Abra a conversa Orion e envie oi"})
    Check(LocalButton.ChatRequest(phrase)==null,phrase);
Check(LocalButton.ChatTitle("Orion A 22:15")=="orion a" && LocalButton.ChatTitle("Orion A ontem")=="orion a","nome sem horário");
foreach(var phrase in new[]{"Mostre os números","mostrar números","numere os links","mostra os botões na tela"})
    Check(BrowserTab.ShowNumbers(VoicePlanner.Clean(phrase)),phrase);
foreach(var phrase in new[]{"Clique no número três","clica no 3","escolha a opção três","número 3"})
    Check(BrowserTab.Number(VoicePlanner.Clean(phrase))==3,phrase);
foreach(var phrase in new[]{"Não clique no três","Digite clique no 3","número 0","número 99","Clique no 1 ou 2"})
    Check(BrowserTab.Number(VoicePlanner.Clean(phrase))==null,phrase);
foreach(var cmd in new[]{"Abrir Brave.","Mostre os números","Clique no número três","Próxima aba","Clique no WhatsApp","Role para baixo"})
    Check(BrowserTab.Immediate(cmd),"prioridade local "+cmd);
foreach(var cmd in new[]{"Não abra o Brave","Digite próxima aba","por que o céu é azul?"})
    Check(!BrowserTab.Immediate(cmd),"preservar consulta "+cmd);
Check(Conversation.Split("Abra o Brave e mostre os números").Length==2,"números no navegador escolhido");
class Scripted(Step[] steps):IAIConnector{
    public int Index;
    public List<string> Images=new();
    public Task<Step> Plan(Config config,string prompt,Frame? image,CancellationToken token){
        Images.Add(image!.Jpeg);
        return Task.FromResult(steps[Index++]);
    }
}
class ProbeDesk(Frame image):IDesktop{
    public int Actions;
    public bool Change,Move,LoseFocus;
    public int Lag,Captures;
    public Task<Frame> Capture(CancellationToken token)=>Task.FromResult(image with{
        Jpeg=Change?Convert.ToBase64String([(byte)(++Captures<=Lag+1?0:Actions)]):image.Jpeg, Left=Move?Actions:0});
    public Task Execute(Step s,Frame before,CancellationToken token){
        if(LoseFocus)throw new InvalidOperationException("Foco alterado");
        Actions++;return Task.CompletedTask;
    }
}
class CatalogHandler(Provider provider):HttpMessageHandler{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken t){
        if(r.Method!=HttpMethod.Get || r.RequestUri!.Host!=new Uri(provider.Url).Host ||
            r.RequestUri.AbsolutePath!="/v1/models")throw new Exception("endpoint");
        var key=provider.Claude?r.Headers.GetValues("x-api-key").Single():r.Headers.Authorization!.Parameter;
        if(key=="negada")return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized));
        if(key!="teste")throw new Exception("autorização");
        return Task.FromResult(new HttpResponseMessage(){Content=JsonContent.Create(new {data=new[]{new{id="z"},new{id="a"},new{id="a"}}})});
    }
}
class Desk(Frame frame):IDesktop{
    public int Actions,Captures;
    public Task<Frame> Capture(CancellationToken token){Captures++;return Task.FromResult(Actions==0?frame:frame with{Jpeg="YWJjZA=="});}
    public Task Execute(Step s,Frame f,CancellationToken token){Actions++;return Task.CompletedTask;}
}
class Fake(Provider p):HttpMessageHandler{
    public int Count;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken t){
        var body=await r.Content!.ReadAsStringAsync(t);
        if(!body.Contains("YWJj") || r.RequestUri!.AbsoluteUri!=p.Url || p.Claude!=r.Headers.Contains("x-api-key") ||
            (p.Remote && !p.Claude)!=(r.Headers.Authorization!=null)) throw new Exception("payload");
        string text=JsonSerializer.Serialize(Count++==0?new Step("click","teste",15,10):new Step("answer","fim"));
        return new(){Content=p.Claude?JsonContent.Create(new{content=new[]{new{text}}}):JsonContent.Create(new{choices=new[]{new{message=new{content=text}}}})};
    }
}
