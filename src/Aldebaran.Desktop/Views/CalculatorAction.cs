using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Text.RegularExpressions;
using Aldebaran.Desktop.Core;

namespace Aldebaran.Desktop.Views;

internal static class CalculatorAction
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    static AutomationElement? Find(AutomationElement parent,string id) =>
        parent.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id));
    internal static bool IsCalculator(AutomationElement display)
    {
        using var p=Process.GetProcessById(display.Current.ProcessId);
        return p.ProcessName is "CalculatorApp" or "Calculator" or "CalculatorApp.Windows";
    }

    internal static IEnumerable<nint> Windows(CancellationToken token)
    {
        var names=new OrCondition(
            new PropertyCondition(AutomationElement.NameProperty,"Calculadora"),
            new PropertyCondition(AutomationElement.NameProperty,"Calculator"));
        var matches=AutomationElement.RootElement.FindAll(TreeScope.Children,names);
        foreach(AutomationElement root in matches){
            token.ThrowIfCancellationRequested();
            var display=Find(root,"CalculatorResults");
            if(display!=null && IsCalculator(display) && Find(root,"equalButton")!=null &&
                root.Current.NativeWindowHandle!=0)yield return root.Current.NativeWindowHandle;
        }
    }
    static decimal? Number(string name)
    {
        var value=Regex.Replace(name.Replace('−','-'),@"[^\d,.\-]","");
        var culture=CultureInfo.GetCultureInfo(name.Contains("exibição",StringComparison.OrdinalIgnoreCase)?"pt-BR":"en-US");
        if(decimal.TryParse(value,NumberStyles.Number,culture,out var n))return n;
        return null;
    }
    internal static async Task<string> Compute(string expression,CancellationToken token)
    {
        var match=Regex.Match(expression,@"\A([0-9]{1,12})([-+*/])([0-9]{1,12})\z");
        if(!match.Success)throw new InvalidDataException("Expressão inválida.");
        decimal a=decimal.Parse(match.Groups[1].Value),b=decimal.Parse(match.Groups[3].Value);
        var op=match.Groups[2].Value;
        decimal expected=op switch{
            "+"=>a+b,"-"=>a-b,"*"=>a*b,"/" when b!=0=>a/b,
            _=>throw new InvalidDataException("Não é possível dividir por zero.")};
        token.ThrowIfCancellationRequested();
        var old=AutomationElement.RootElement.FindAll(TreeScope.Children,Condition.TrueCondition)
            .Cast<AutomationElement>().Select(w=>w.Current.NativeWindowHandle).ToHashSet();
        var launchResult=await Navigation.OpenInstalled("calculadora",Task.Run(Navigation.IndexApps,token),token);
        if(!launchResult.StartsWith("Abri "))throw new InvalidOperationException(launchResult);
        for(int i=0;i<65;i++)
        {
            await Task.Delay(105,token);
            nint h=GetForegroundWindow();
            if(h==0 || old.Contains((int)h))continue;
            var w=AutomationElement.FromHandle(h);
            if(w.Current.Name is not ("Calculadora" or "Calculator"))continue;
            var display=Find(w,"CalculatorResults");
            var formula=Find(w,"CalculatorExpression");
            if(display==null || formula==null || !IsCalculator(display) || Find(w,"equalButton")==null)continue;
            if(Number(display.Current.Name)!=0)throw new InvalidOperationException("A Calculadora já tem um valor. Operação interrompida.");
            var last=display.Current.Name;
            var previousFormula=formula.Current.Name;
            string digits="";
            void Guard(){
                token.ThrowIfCancellationRequested();
                if(GetForegroundWindow()!=h || display.Current.Name!=last || formula.Current.Name!=previousFormula)
                    throw new InvalidOperationException("A janela, o visor ou a expressão mudou. Parei a operação.");
            }
            foreach(var ch in expression+"=")
            {
                var id=ch switch {
                    '+'=>"plusButton",'-'=>"minusButton",'*'=>"multiplyButton",
                    '/'=>"divideButton",'='=>"equalButton",_=>$"num{ch}Button"
                };
                Guard();
                var button=Find(w,id) ?? throw new InvalidOperationException("Use a Calculadora no modo Padrão.");
                if(button.Current.ProcessId!=display.Current.ProcessId || !button.Current.IsEnabled)
                    throw new InvalidOperationException("Controle da Calculadora indisponível.");
                await AgentPointer.Show(button.Current.BoundingRectangle,ch.ToString(),token);
                Guard();
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                if(char.IsDigit(ch))digits+=ch;
                else digits="";
                decimal wanted=ch=='='?expected:digits.Length==0?a:decimal.Parse(digits);
                bool verified=false;
                for(int tries=0;tries<24;tries++){
                    await Task.Delay(32,token);
                    if(GetForegroundWindow()!=h)break;
                    var seen=display.Current.Name;
                    var eq=formula.Current.Name;
                    if(ch=='=' && !eq.Contains('='))continue;
                    if(ch!='=' && !char.IsDigit(ch) && eq==previousFormula)continue;
                    var actual=Number(seen);
                    if(actual==null || Math.Abs(actual.Value-wanted)>Math.Max(1,Math.Abs(wanted))*0.000000000000001m)continue;
                    last=seen;previousFormula=eq;verified=true;
                    break;
                }
                if(!verified)throw new InvalidOperationException("O visor não confirmou a operação. Parei antes de informar um resultado incorreto.");
            }
            Guard();
            return $"{expression} = {expected.ToString(CultureInfo.GetCultureInfo("pt-BR"))}";
        }
        throw new InvalidOperationException("Não encontrei uma nova Calculadora em foco. As janelas existentes foram preservadas.");
    }
}
