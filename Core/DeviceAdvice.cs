namespace Core;

public static class DeviceAdvice
{
    public static string Describe(Device device)
    {
        if(device.Presence==Presence.Absent)
            return "Esta instância está ausente. Reconecte o dispositivo e faça outra leitura antes de pesquisar atualizações.";
        if(device.Presence!=Presence.Present || device.ConfigRet!=0 || device.DevNodeStatus==null)
            return "O Windows não confirmou o estado desta instância. Repita a leitura antes de decidir sobre o driver.";
        string next=device.ActiveProblem switch
        {
            28 when device.InstanceId.StartsWith(@"SWD\",StringComparison.OrdinalIgnoreCase)
                => "O Windows enumerou este dispositivo por software. Identifique o aplicativo que o criou e confira se ele oferece reparo ou atualização do componente. Consulte também o Windows Update.",
            28 => "Consulte o Windows Update e pesquise os IDs de hardware no catálogo. Confira o fabricante e o modelo antes de escolher um pacote.",
            43 => "Verifique a conexão e os eventos do dispositivo. Se a falha começou após uma atualização, confira o histórico e os backups antes de trocar o driver.",
            22 => "Confira no Gerenciador de Dispositivos se a desativação foi intencional.",
            45 => "Verifique a conexão e atualize o inventário.",
            10 or 31 or 39 => "Consulte os eventos no Gerenciador de Dispositivos e compare a versão atual com a última leitura.",
            null => "Consulte as alternativas na aba Resultados. A ausência de erro PnP não informa se há uma versão mais recente.",
            _ => "Consulte os eventos desta instância no Gerenciador de Dispositivos."
        };
        if(device.ActiveProblem==28 && string.IsNullOrWhiteSpace(device.InfPath))
            next+=" Sem INF atual, o aplicativo não consegue exportar o driver para backup e mantém a instalação bloqueada.";
        return device.Diagnosis+". "+next;
    }
}
