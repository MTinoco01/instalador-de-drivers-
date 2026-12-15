namespace Core;

public record HealthScore(int? Value,string[] Criteria,string[] Advice)
{
    public static HealthScore Evaluate(double? ram,double? free,double? cpu,double? gpu,
        int? crashes,int? blueScreens,int? slowStarts)
    {
        int total=0,loss=0;
        var criteria=new List<string>();
        var advice=new List<string>();
        void Rate(string name,int weight,int? penalty,string tip){
            if(penalty==null){criteria.Add(name+" · sem dados");return;}
            total+=weight;loss+=penalty.Value;
            criteria.Add($"{name}   {weight-penalty.Value} de {weight}");
            if(penalty>0)advice.Add(tip);
        }
        Rate("RAM",20,ram==null?null:ram>=95?20:ram>=85?10:0,"Confira em Ver consumo por aplicativo quais programas usam mais memória.");
        Rate("Espaço no disco do Windows",20,free==null?null:free<5?20:free<15?10:0,"Use Analisar armazenamento antes de limpar o disco.");
        Rate("Temperatura da CPU",10,cpu==null?null:cpu>=90?10:cpu>=82?5:0,"CPU quente. Confira a ventilação e teste o perfil Equilibrado.");
        Rate("Temperatura da GPU",10,gpu==null?null:gpu>=85?10:gpu>=78?5:0,"GPU quente. Teste um limite de FPS mais baixo.");
        Rate("Falhas de aplicativos",10,crashes==null?null:Math.Min(10,crashes.Value*2),"Verifique as versões dos aplicativos que falharam recentemente.");
        Rate("Telas azuis",20,blueScreens==null?null:blueScreens>0?20:0,"Confira o código de parada e as alterações de hardware ou drivers anteriores à falha.");
        Rate("Inicialização",10,slowStarts==null?null:Math.Min(10,slowStarts.Value*5),"Revise os programas listados em Aplicativos de inicialização no Gerenciador de Tarefas.");
        return new(total==0?null:(int)Math.Round(100d*(total-loss)/total),criteria.ToArray(),advice.ToArray());
    }
}
