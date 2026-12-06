# Validação da Etapa 1

## Executado em Windows 10 x64, build 19045

O alvo do produto continua sendo Windows 11 x64 e ARM64. O teste local de leitura foi complementar.

| Verificação | Resultado |
| --- | --- |
| Scanner C# compilado em memória no PowerShell 7.6 | 236 instâncias, zero erros de leitura na geração comparada |
| PnPUtil /enum-devices /connected | 189 IDs, nenhuma divergência com o scanner |
| PnPUtil /enum-devices /disconnected | 47 IDs, nenhuma divergência |
| PnPUtil /enum-devices /problem 28 | 1 ID, nenhuma divergência |
| Propriedades de vínculo | 231 instâncias com INF, versão e data |
| Casos sintéticos do scanner | Códigos 10, 22, 28, 31, 39, 43 e 45, máscara de problema, CONFIGRET, data UTC, JSON, Unicode, lista longa, entradas inválidas e conflitos de presença passaram |
| Scripts SQL em SQLite real via Node | Tabelas, WAL, integridade, restrições, FK, rollback e rejeição de JSON inválido passaram |
| XAML | Árvore visual carregada pelo leitor WPF sem os eventos de code-behind. XML validado |
| WMI | O ambiente negou acesso às quatro classes. O scanner principal continuou funcionando |

## Ainda requer execução

- Compilar a solução com SDK .NET 10, MSBuild C++, Windows SDK e pacotes NuGet em ambas as arquiteturas. O ambiente de teste não forneceu essa cadeia e o acesso de restauração estava indisponível.
- Rodar Tests.exe para validar Microsoft.Data.Sqlite, a falha induzida no journal, o cache reaberto e a DLL nativa. Exercitar a janela com eventos reais, conta padrão, WMI permitido e negado.
- Comparar no Windows 11 com PnPUtil e Gerenciador de Dispositivos, incluindo inbox, OEM, dispositivo desabilitado e falha 43 real quando disponível. Não provocar falhas de hardware para o teste.
- Conectar e remover um periférico durante a coleta. Confirmar nova geração e ausência de classificação definitiva quando houver conflito persistente. Validar encerramento durante notificações e leitura.
- Medir p95 frio e aquecido com 400 devnodes em SSD. Uma leitura local isolada não comprova a meta de desempenho.

Nenhum driver, serviço, chave de dispositivo ou arquivo do Driver Store foi modificado. Não há inventário pessoal no pacote de código.
