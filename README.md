# Atualizador para Windows x64

Execute Abrir.cmd na pasta do projeto. O modo gerenciado agora recebe notificações PnP por CfgMgr32 e verifica assinaturas incorporadas com WinVerifyTrust diretamente pelo Windows. A política de revogação pode precisar de rede. Uma falha de validação não comprova corrupção.

- Para ampliar a busca, selecione um dispositivo e clique em **Pesquisar no catálogo Microsoft**. Escolha um ID ou confirme a lista completa. A pesquisa consulta a primeira página por ID, agrupa pacotes repetidos e identifica falhas parciais. Se a rede bloquear o aplicativo, tente **Pesquisar no navegador**. A abertura da janela não envia IDs. A extração de CAB exige a versão nativa.
- Em Dispositivos, clique em **Buscar atualizações** para consultar a fonte online configurada no Windows. Para trabalhar offline, abra **Atualizações → Consultar cache local**. O cache pode estar desatualizado.
- A lista associa IDs completos aos dispositivos presentes. Um pacote pode aparecer em várias linhas. A versão extraída do título serve apenas para comparação. Uma consulta vazia não comprova que todos os drivers estejam atualizados.
- **Ver dispositivo** abre a instância correspondente. **Baixar e indexar** pede confirmação e consulta a fonte online, inclusive quando a lista veio do cache. Depois, confira o INF em **Resultados**. A pesquisa não instala drivers.
- Se a consulta falhar, confira a origem e o horário da última lista. **Parar de esperar** libera a interface, mas o Windows pode continuar a pesquisa até concluir.

- Em Dispositivos, escolha uma instância com INF publicado como oemNN.inf.
- Em Backups, use Exportar cópia local. O programa consulta a localização do pacote pela SetupAPI, lê os arquivos e cria driver.zip e manifest.json em dist-managed/Dados/Copias. Conferir cópia compara os hashes SHA-256 com o manifesto local. Quem puder alterar ambos pode substituir os hashes. Estas cópias não autorizam reinstalação.
- Em Fontes, Indexar driver instalado adiciona o pacote selecionado ao catálogo local. Isso pode consumir espaço. Para identificar versões novas, importe outros pacotes ou consulte as fontes online.
- Em Resultados, Comparar todos os presentes procura alternativas no catálogo local. Nenhuma instalação é iniciada.
- Em Diagnóstico, Verificar assinatura consulta a confiança do Windows no arquivo escolhido. O teste não comprova a associação de um SYS a um CAT externo.

Instalação, restauração administrativa e remoção de dispositivos continuam restritas ao executor para Windows 11. O instalador das ferramentas C++ exige conexão com a Microsoft.

## Preparar a DLL nativa

Abra **Preparar-Nativo.cmd** como usuário comum. O iniciador procura MSVC e Windows SDK. Se faltarem, baixa o instalador oficial do Visual Studio Build Tools 2022, verifica a assinatura da Microsoft e solicita UAC para instalar as ferramentas C++. A instalação requer internet e espaço em disco. Não reinicia o Windows automaticamente. Se o download falhar, coloque o [instalador oficial](https://aka.ms/vs/17/release/vs_BuildTools.exe) na raiz do projeto com o nome vs_BuildTools.exe e abra o iniciador novamente.

Depois da instalação, o script compila a DLL, publica os executáveis e testa as funções exportadas, SHA-256, rejeição de arquivo sem assinatura e notificações PnP. Abrir.cmd só prioriza a versão nativa após os testes locais. O marcador não comprova segurança de instalação, rollback ou compatibilidade de hardware. O script não provisiona o auxiliar elevado e não instala drivers.

A versão nativa usa a pasta de dados padrão do usuário. O catálogo gerenciado anterior continua em dist-managed/Dados. Para voltar à versão gerenciada, abra dist-managed/Ui.exe diretamente. O executor de mutações exige Windows 11. A máquina atual usa Windows 10 x64. Nenhum bloqueio de plataforma foi removido.

# Versão executável x64

Extraia tudo em uma pasta gravável e abra Abrir.cmd. A versão gerenciada está em dist-managed\Ui.exe. Requer .NET Desktop Runtime 10 x64. O servidor opcional também requer ASP.NET Core Runtime 10. Estes componentes já estavam instalados no computador usado no teste.

O iniciador procura a versão nativa em dist, a gerenciada em dist-managed e por último o inventário em PowerShell. O marcador portable.flag mantém os bancos, preferências e logs na subpasta Dados. Proteja essa pasta e não compartilhe seu conteúdo.

A versão gerenciada inclui sete abas, inventário, histórico local, comparação, importação de pastas INF, exclusões e diagnóstico. Os controles de instalação, recuperação administrativa, extração isolada e validação nativa estão desativados sem NativeBridge.dll. Consultas online dependem da conexão e das permissões do Windows.

A interface funciona sem servidor. Para testar a API local, abra Catalogo.cmd. Escolha uma senha forte com pelo menos 16 caracteres. Guarde a senha e faça backup privado de Dados. A chave ECDSA fica cifrada com AES-256-GCM e PBKDF2-SHA256. A chave pública dessa modalidade é password-catalog-public.der. O modo padrão de CatalogService.exe continua usando CNG. Feche a API com Ctrl+C.

Para recompilar sem C++, use .\build.ps1 -ManagedOnly. Acrescente -Offline se os pacotes já estiverem no cache. As instruções de instalação administrativa abaixo se aplicam exclusivamente à compilação nativa de laboratório.

# Atualizador local para Windows

## Abrir agora

Dê dois cliques em **Abrir.cmd** na pasta extraída. Sem compilação em dist ou dist-managed, ele abre o inventário WPF portátil pelo PowerShell 7.6. O iniciador procura o runtime disponível neste computador, uma instalação padrão e o PATH. Mantenha a pasta Core junto dos scripts. A janela permite pesquisar, filtrar, ver IDs e repetir a leitura sem elevação. Também funciona com `pwsh -NoProfile -STA -File .\Inventario.ps1`.

## Versão completa em desenvolvimento

O código inclui as etapas 1 a 4. Há limitações e testes pendentes descritos em VALIDACAO.md. Use uma máquina de laboratório para testar operações administrativas. Nenhuma mudança de driver é executada ao abrir o aplicativo.

| Projeto | Uso |
| --- | --- |
| Ui | WPF asInvoker, inventário, alternativas, exclusões, fontes, recuperação, diagnóstico e preferências |
| Core | SetupAPI, CfgMgr32, WMI opcional, SQLite, comparação, ingestão, assinatura, transferência, diagnósticos e IPC |
| NativeBridge | C++20, notificações, AppContainer, BCrypt, WinVerifyTrust, restauração e NewDev |
| Extractor | Processo de extração com limites por item, tamanho total, quantidade, tempo e memória |
| CatalogService | Minimal API vinculada ao IPv4 de loopback |
| InstallerWorker | Auxiliar UAC de uma operação por processo |
| Tests | Casos sintéticos e integração local |

### Compilar

Instale SDK .NET 10 LTS, Desktop Runtime 10, ASP.NET Core Runtime 10, Visual Studio Build Tools compatível com MSBuild e C++ para desktop, Windows SDK e ferramentas MSVC da arquitetura desejada. A primeira restauração usa pacotes públicos do NuGet ou uma fonte local equivalente. Não há assinatura comercial ou API paga.

Execute na pasta da solução, sem elevação.

```powershell
.\build.ps1 -Arch x64 -Run
# Para ARM64, use uma pasta de compilação independente
.\build.ps1 -Arch ARM64
```

O script publica em dist e executa Tests.exe quando a arquitetura coincide. Para a interface, use dist\Ui.exe. Para a API opcional, execute dist\CatalogService.exe 47831. O aplicativo usa o SQLite diretamente e funciona sem o servidor. O scanner portátil permanece acessível por Inventario.ps1.

### Catálogo

Em Fontes, importe uma pasta dedicada com INF, CAT e arquivos do pacote ou consulte o Microsoft Update Catalog. A consulta pelo WUA fica em Atualizações. O parser usa SetupOpenInfFileW e modelos explicitamente decorados NTamd64 ou NTarm64. Pacotes importados entram como piloto e certificação desconhecida. A importação não é prova de confiança. O site do catálogo pode mudar. O WUA respeita a política configurada e pode exigir licença ou permissões. Nenhum termo é aceito automaticamente.

Selecione um dispositivo e compare alternativas em Resultados. A ordem considera elegibilidade, tipo de ID, escopo OEM e perfil de estabilidade ou versão. Downgrade de data ou versão é bloqueado. A escolha final depende do ranking do Windows. Para revogar, escolha um candidato e informe o motivo. Exclusões temporárias podem ser desfeitas.

A API oferece GET /v1/index, POST /v1/matches, GET /v1/releases/{id} e GET /v1/revocations. Os envelopes JWS usam ES256 e chave CNG do usuário. A chave pública é exportada em catalog-public.der após publicação. A assinatura deve ser verificada com chave previamente conferida. O corpo de matches aceita o contrato MatchRequest de Core/Catalog/Matching.cs, sem ID de instância. Exemplo de consulta local usando dados fictícios:

```powershell
$body = @{hardware=@('USB\VID_1234&PID_5678');compatible=@();arch='x64';os='10.0.26100';classGuid='ca3e7ab9-b4c3-4ae6-8251-579ef933890f';bound=$false;present=$true;problem=28;preference='StabilityFirst'} | ConvertTo-Json
Invoke-RestMethod http://127.0.0.1:47831/v1/matches -Method Post -ContentType application/json -Body $body
```

Os bancos catalog.db e inventory.db, pacotes, preferências e logs ficam em %LocalAppData%\Atualizador. Cada conexão exige WAL, chaves estrangeiras e synchronous FULL. O inventário mantém dez gerações. Nenhum dado é enviado automaticamente a um catálogo remoto.

### Operações administrativas em laboratório

Somente após revisar a distribuição e testar em uma VM com snapshot, o script Provisionar-Laboratorio.ps1 pode copiar uma compilação confiável para uma pasta nova em Arquivos de Programas. Execute apenas esse provisionamento em terminal administrativo. Feche o terminal e abra a cópia de Ui.exe como usuário comum. A UI solicita UAC para o auxiliar, que exige o mesmo SID e sessão. Confira a impressão da chave no primeiro uso. O script não registra serviço permanente.

O auxiliar mantém operações e backups em %ProgramData%\Atualizador. Exige Windows 11 nativo, classe permitida, backup OEM exportável, assinatura e associação ao CAT, novo ponto de restauração comprovado e autorização explícita. O estágio usa pnputil. O vínculo individual usa DiInstallDevice. O retorno ao pacote anterior usa o ID de backup e nova confirmação. A aba Backups permite consultar e reconciliar após interrupção. Nunca reinicia automaticamente.

Dispositivos sem pacote OEM exportável, incluindo muitos casos de código 28, permanecem apenas para diagnóstico e pesquisa. Não desative as verificações para contornar esse bloqueio.

### Utilitários

O diagnóstico resume adaptadores, áudio, vídeo e runtimes registrados. A inspeção PE lê importações normais e tardias sem executar o jogo. Uma DLL não localizada nas pastas consultadas pode ser resolvida pelo Windows de outra forma. Game Boost reduz a prioridade de um aplicativo escolhido da sessão e guarda PID, horário e prioridade para desfazer. Após encerramento inesperado, use Restaurar prioridade. A remoção de instância ausente é individual e protegida pelas mesmas exigências de recuperação.
