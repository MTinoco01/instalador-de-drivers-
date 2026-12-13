# Atualizador para Windows 10 e 11

## Comece pelo SCAN

[Ver tela inicial](docs/interface/inicio.png) · [Ver resultado local](docs/interface/resultado.png) · [Ver exemplo com ofertas simuladas](docs/interface/oferta-teste.png)

O campo **Buscar** filtra por nome, identificador, fornecedor ou versão. A lista ao lado separa versões mais recentes, ofertas para revisar e problemas do Windows. O título conta cada dispositivo uma vez, mesmo quando duas fontes oferecem pacotes para ele. O contador de ofertas inclui as alternativas de ambas as fontes.

Abra **Abrir.cmd** e clique no círculo **SCAN**. A tela inicial usa o inventário do Windows, o catálogo desta edição e o cache local do Windows Update. Para consultar a fonte online configurada no Windows, marque a opção antes de iniciar. A leitura não instala drivers. Ao abrir outras áreas antes do primeiro scan, o aplicativo pode ler o inventário necessário para essas telas.

O resumo separa ofertas e problemas PnP. **Comparar** abre a alternativa do catálogo em Resultados. **Ver oferta** mostra os dados do Windows Update e a opção de baixar e indexar. **Ver dispositivo** abre o diagnóstico. Um pacote oferecido ainda pode exigir revisão. Uma consulta parcial ou sem ofertas não comprova que todos os drivers estejam atualizados.

Use **Novo scan** para repetir a busca. A prévia tem catálogo próprio. Para incluir pacotes manuais, abra **Fontes**. A cópia administrativa instalada permanece na versão anterior.

### Pesquisar na internet por dispositivo

No **Início**, as duas opções são independentes e começam desmarcadas.

- **Windows Update online** consulta as ofertas do serviço configurado no Windows. Sem essa opção, o programa consulta o cache do Windows.
- **Catálogo Microsoft por dispositivo** envia à Microsoft o primeiro ID de hardware válido de cada dispositivo presente. IDs repetidos geram uma única consulta. A busca lê a primeira página por ID. Para consultar IDs adicionais ou forçar uma atualização, abra **Catálogo Microsoft** no resumo.
- As respostas bem-sucedidas, inclusive as vazias, ficam em `Dados\ConsultasMicrosoft` por até 24 horas na prévia. A consulta local pode reaproveitá-las. Falhas e consultas interrompidas ficam separadas de uma resposta vazia. Após três falhas consecutivas, a pesquisa em lote pausa.

Em **Ver pacotes**, escolha uma alternativa e use **Baixar CAB e indexar**. Para uma oferta do Windows Update, use **Ver oferta** e **Baixar e indexar**. Após confirmação, o aplicativo importa o pacote e abre a comparação dos alvos encontrados para aquele dispositivo. Confira os motivos em **Resultados** e repita o SCAN para atualizar o resumo.

Uma ocorrência no site é uma pista. A comparação local usa o INF, os identificadores, a arquitetura, a versão do Windows, as restrições OEM e as revogações disponíveis. Um candidato ainda precisa das verificações de assinatura e backup antes da instalação. O programa não espelha todo o catálogo nem consulta agregadores comerciais. O formato do site pode mudar.
### Consulta multifonte

No SCAN, marque **Consultar fabricantes online** para buscar metadados em paralelo com a consulta ao Windows Update. Em **Fontes → Fabricantes**, a consulta pode ser executada separadamente. A detecção usa os IDs do inventário, o fabricante e modelo do computador e o modelo da CPU. A consulta externa usa páginas de produto ou códigos de modelo e sistema, sem enviar número de série ou identificador da instância.

- Acer Nitro AN515-43 e AMD Ryzen 7 3750H usam as páginas específicas desses modelos. NVIDIA GeForce usa a relação de produtos e exige um identificador único para o nome da GPU. Outros modelos e marcas podem apresentar somente um atalho de suporte.
- O cache local em Fabricantes vale 24 horas. Uma falha mantém os dados anteriores com a data da consulta. Referências offline são exemplos reais de versões publicadas, sem garantia de serem as mais recentes. A lista da Acer pode incluir componentes de outras configurações do mesmo modelo.
- O filtro Fabricantes separa essas referências das ofertas verificadas pelo INF. Versões comerciais de software e versões de drivers no Windows podem usar numerações diferentes.
- Para ZIPs identificados no domínio oficial de downloads da Acer, a opção de baixar e comparar usa o extrator isolado e o catálogo local. Nenhum instalador de fabricante é executado. Para AMD e NVIDIA, confira os dados no portal oficial. O SCAN nunca instala drivers.
- Origem das referências de 13/12/2026 — [Acer](https://www.acer.com/us-en/support/product-support/Nitro%20AN515-43/), [AMD](https://www.amd.com/pt/support/downloads/drivers.html/processors/ryzen/ryzen-3000-series/amd-ryzen-7-3750h.html) e [NVIDIA](https://www.nvidia.com/download/driverResults.aspx/282413/en-us/1000/).


## Qual arquivo abrir

| Arquivo | Uso |
|---|---|
| `Abrir-Previa.cmd` | Abre a última prévia testada, com os novos diagnósticos e uma pasta de dados própria. |
| `Abrir.cmd` | Abre a interface nova quando há prévia. Para acessar os dados da publicação anterior, execute `Abrir.cmd --projeto`. |
| `Abrir-Instalado.cmd` | Abre a cópia protegida em Arquivos de Programas. |
| `Testar-Auxiliar.cmd` | Solicita UAC para diagnóstico de leitura na cópia protegida. |
| `Validar-Tudo.cmd` | Compila o código, testa a integração e grava relatórios locais. Execute como usuário comum. |

Na prévia, abra **Dispositivos** e selecione **Problema ativo**. O painel de detalhes explica o código observado. Para o código 28, uma correspondência do catálogo fica em revisão ou bloqueada. Sem o driver atual para exportar, a instalação automática continua bloqueada.

Cada publicação de prévia começa com dados separados em `artifacts\preview\<id>\Dados`. Os catálogos anteriores, as preferências e os históricos permanecem onde estavam. A prévia usa a ponte nativa e mantém as operações administrativas desabilitadas. Para testar novamente a edição protegida, use o atalho específico.

### Compilação e validação local

No PowerShell 7, execute na raiz do projeto, com o SDK .NET 10, Visual Studio Build Tools 2022 C++ v143, Windows SDK e pacotes NuGet locais. O script chama MSBuild para C++ e o SDK .NET para C#. A compilação direta da solução inteira por `dotnet build` pode falhar com MSB4278.

```powershell
.\build.ps1 -BuildOnly -Offline
.\build.ps1 -Preview -Offline
.\Validar-Tudo.cmd
```

O primeiro comando compila sem publicar. O segundo também compila, publica em uma nova pasta e só troca a referência da prévia após os testes. Ambos preservam `dist` e a instalação protegida. Retire `-Offline` da compilação se precisar restaurar pacotes do NuGet.

A validação grava `Resumo.md`, `resultado.json` e um log por etapa em `artifacts\validacao\<data-hora>`. O retorno 0 indica sucesso nas etapas executadas, 1 indica falha e 2 indica dependência ausente. A conferência adicional de schemas usa Node com `node:sqlite`. O teste WPF só roda quando existe prévia e verifica essa publicação. Gere outra prévia depois de mudar a interface. A integração sempre usa a compilação atual. O teste de cópia OEM exporta um pacote pequeno para uma pasta temporária. O catálogo HTTP de teste usa loopback e os downloads usam respostas simuladas.

A verificação da instalação compara os arquivos protegidos com o manifesto de `dist` e confere proprietários e permissões de escrita. Essa comparação local não comprova a identidade do editor. A validação automática não pede UAC, instala drivers nem cria pontos de restauração.

## Testar o auxiliar no Windows

Dê dois cliques em **Testar-Auxiliar.cmd** como usuário comum. O atalho confere os arquivos da instalação, abre ou reutiliza a janela instalada e aciona o diagnóstico na aba **Backups**. Confirme o pedido do Windows para o auxiliar da pasta de instalação. Leia o resultado no rodapé do aplicativo, inclusive eventuais itens pendentes. O diagnóstico não instala drivers nem cria pontos de restauração.

O atalho mantém o resultado no terminal e salva um arquivo de texto por tentativa em `artifacts\diagnosticos` após acionar o botão. Se não identificar uma resposta nova em 150 segundos, registra a falta de confirmação. Confira o aplicativo antes de repetir. Revise os detalhes antes de compartilhar o relatório, pois mensagens de erro podem conter caminhos locais.

Para apenas localizar o botão, execute `Testar-Auxiliar.cmd -SomenteAbrir`. Se a instalação ainda não existir, execute **Configurar-Auxiliar.cmd** primeiro. A cópia portátil continua disponível por **Abrir.cmd**.

## Pesquisa para vários dispositivos

Abra **Atualizações → Pesquisar vários dispositivos**. A lista usa o inventário disponível na abertura da janela. Feche e reabra a pesquisa após conectar outro dispositivo. Filtre por problema PnP ou ausência de INF, ou selecione os itens individualmente. A lista começa com todos os presentes que têm ID pesquisável.

Por padrão a consulta usa o primeiro ID de hardware válido por dispositivo. Para ampliar a busca, marque **Consultar todos os IDs de cada dispositivo**. Confira os IDs antes de autorizar o envio à Microsoft. A pesquisa lê a primeira página por ID e agrupa pacotes pelo identificador da publicação. Uma ocorrência exige conferência do INF antes de decidir sobre instalação.

A busca pausa após três falhas consecutivas. **Pesquisar pendentes e falhas** reutiliza consultas concluídas na sessão. **Consultar novamente** atualiza também as anteriores. O relatório JSON contém identificadores locais, horários, erros e resultados. Revise esses dados antes de compartilhar. Nenhum driver é instalado pela pesquisa.

## Testes locais

Execute **Testar.cmd** para repetir os testes. Quando existe uma publicação nativa validada, o script confere a DLL e executa a suíte nativa Release. Caso contrário, executa a suíte gerenciada. O catálogo de teste usa uma porta temporária em 127.0.0.1, um INF fictício e uma chave descartável. O teste de interrupção encerra apenas o gravador que ele próprio iniciou. A validação de cópia escolhe um pacote OEM instalado e altera somente uma cópia temporária. Se não existir pacote OEM exportável, essa verificação falhará. Nenhum teste instala drivers.

O comando verifica a versão selecionada. A aprovação da suíte não comprova que o SQLite foi atualizado. O processo de publicação também verifica a versão mínima com --require-current-sqlite.

## Atualizar o SQLite da versão gerenciada

Feche o Atualizador e o catálogo local. Execute **Atualizar-SQLite.cmd** na raiz do projeto com acesso ao NuGet. O script usa o SDK .NET 10 e PowerShell 7, sem elevação. O projeto usa Microsoft.Data.Sqlite.Core 10.0.8, SQLitePCLRaw.bundle_e_sqlite3 3.0.5 e o pacote SQLite 3.54.1 do NuGet público.

A compilação ocorre em uma pasta separada. Antes de publicar, o script confere a versão carregada, executa os testes e compara os hashes das bibliotecas. O aplicativo anterior continua disponível se a obtenção ou os testes falharem. A substituição preserva dist-managed/Dados e guarda os arquivos substituídos em artifacts/sqlite-*/anterior. Em caso de erro durante a cópia, tenta desfazer as substituições. Uma queda de energia nessa etapa pode exigir recuperação manual.

Para usar uma pasta local com os pacotes NuGet e suas dependências, execute no PowerShell 7:

    .\Atualizar-SQLite.ps1 -FonteLocal C:\PacotesNuGet

O comando atualiza a versão gerenciada. Para atualizar uma instalação nativa, recompile e provisione o conjunto completo após validar as dependências. O script não altera drivers nem substitui o SQLite do Windows.

## Antes de instalar

Selecione um dispositivo e use **Backups → Verificar requisitos de instalação**. O relatório é local e não solicita UAC. A interface e o executor reconhecem Windows 10 cliente nas builds 19041 a 19045 e Windows 11 cliente a partir da build 22000. O processo precisa corresponder à arquitetura x64 ou ARM64 do sistema. A compatibilidade de plataforma não garante a aprovação de um pacote. O perfil testado em modo gerenciado é Windows 10 22H2 x64.

O executor verifica a versão do SQLite carregado. A edição gerenciada foi atualizada e testada com SQLite 3.54.1. O mínimo adotado para CVE-2025-6965 é 3.50.2. Consulte o [aviso de segurança](https://github.com/advisories/GHSA-2m69-gcr7-jv3q). A versão do pacote NuGet e a versão do mecanismo SQLite são diferentes.

Para preparar a compilação C++, execute Preparar-Nativo.cmd. Se o download estiver indisponível, coloque o instalador oficial vs_BuildTools.exe junto ao script. O script confere a assinatura antes da instalação. O instalador também precisa dos componentes MSVC e Windows SDK disponíveis.

### Recuperação assistida

- Após RebootPending ou interrupção durante uma alteração, reinicie e use **Backups → Reconciliar operações**. O auxiliar procura uma inicialização posterior no log Sistema e confere novamente o vínculo. A reconciliação não repete a instalação.
- RollbackPending bloqueia novas instalações. Use o identificador de backup do histórico para solicitar a restauração dirigida. O auxiliar pede confirmação e verifica o resultado antes de registrar RolledBack.
- Se faltar a evidência de inicialização, o ponto não tiver encerramento comprovado ou o backup estiver indisponível, preserve o histórico e os arquivos de recuperação para revisão manual. Operações antigas podem não ter o marcador de inicialização.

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

Para instalar ou restaurar, o executor confere /export-driver e /add-driver na ajuda do PnPUtil local. A remoção exige /export-driver e /remove-device. Cada INF permanece sujeito aos limites de build e arquitetura. O instalador das ferramentas C++ exige conexão com a Microsoft.

## Preparar a DLL nativa

O projeto C++20 seleciona explicitamente o conjunto de ferramentas v143 do Visual Studio 2022 em x64 e ARM64. Se aparecer MSB8020 citando v100, confira se está compilando a versão atual de NativeBridge.vcxproj. Para recompilar usando os pacotes NuGet locais, execute ./Preparar-Nativo.ps1 -Offline no PowerShell 7.

Abra **Preparar-Nativo.cmd** como usuário comum. O iniciador procura MSVC e Windows SDK. Se faltarem, baixa o instalador oficial do Visual Studio Build Tools 2022, verifica a assinatura da Microsoft e solicita UAC para instalar as ferramentas C++. A instalação requer internet e espaço em disco. Não reinicia o Windows automaticamente. Se o download falhar, coloque o [instalador oficial](https://aka.ms/vs/17/release/vs_BuildTools.exe) na raiz do projeto com o nome vs_BuildTools.exe e abra o iniciador novamente.

Depois da instalação, o script compila a DLL, publica os executáveis e testa as funções exportadas, SHA-256, rejeição de arquivo sem assinatura e notificações PnP. Abrir.cmd só prioriza a versão nativa após os testes locais. O marcador não comprova segurança de instalação, rollback ou compatibilidade de hardware. O script não provisiona o auxiliar elevado e não instala drivers.

No projeto, a versão nativa em dist reutiliza dist-managed/Dados quando encontra Atualizador.sln e dist-managed/portable.flag. Uma instalação separada usa a pasta padrão do usuário. O marcador portable.flag na própria pasta do executável tem precedência. Para voltar à versão gerenciada, abra dist-managed/Ui.exe diretamente. A aba Backups identifica o Windows e informa quais componentes ainda faltam. Os atalhos abrem o Windows Update e o Gerenciador de Dispositivos.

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

Execute **Configurar-Auxiliar.cmd** como usuário comum a partir de uma cópia confiável do projeto. A janela do Windows solicita elevação para provisionar os executáveis em Arquivos de Programas. Confira a origem antes de confirmar. O manifesto SHA-256 local detecta divergências em relação à compilação testada. Quem puder modificar o código e o manifesto também poderá substituí-los. A distribuição de desenvolvimento ainda não tem assinatura de editor.

O instalador aceita somente a lista de arquivos prevista, confere os hashes antes e depois da cópia e recusa substituir uma instalação diferente. A interface volta a abrir como usuário comum. Nas próximas vezes, execute **Abrir-Instalado.cmd** para usar a cópia protegida. **Abrir.cmd --projeto** abre a publicação anterior. A cópia instalada usa o catálogo e as preferências em %LocalAppData%\Atualizador. O histórico portátil permanece no projeto e não é migrado automaticamente.

Na cópia instalada, abra **Backups → Testar auxiliar · UAC**. Confirme com a mesma conta. O diagnóstico verifica o canal autenticado, a plataforma, SQLite, a DLL, o log de inicialização, o PnPUtil e a leitura dos pontos existentes. Esse teste não cria pontos nem altera drivers. Valide a instalação e a reversão de pacotes em uma VM com snapshot antes de usar essas operações no computador principal.

O auxiliar mantém operações e backups em %ProgramData%\Atualizador. Exige Windows 10 ou 11 na matriz acima, processo nativo, classe permitida, backup OEM exportável, assinatura e associação ao CAT, novo ponto de restauração comprovado e autorização explícita. O estágio usa pnputil. O vínculo individual usa DiInstallDevice. O retorno ao pacote anterior usa o ID de backup e nova confirmação. A aba Backups permite consultar e reconciliar após interrupção. Nunca reinicia automaticamente.

Dispositivos sem pacote OEM exportável, incluindo muitos casos de código 28, permanecem apenas para diagnóstico e pesquisa. Não desative as verificações para contornar esse bloqueio.

### Utilitários

O diagnóstico resume adaptadores, áudio, vídeo e runtimes registrados. A inspeção PE lê importações normais e tardias sem executar o jogo. Uma DLL não localizada nas pastas consultadas pode ser resolvida pelo Windows de outra forma. Game Boost reduz a prioridade de um aplicativo escolhido da sessão e guarda PID, horário e prioridade para desfazer. Após encerramento inesperado, use Restaurar prioridade. A remoção de instância ausente é individual e protegida pelas mesmas exigências de recuperação.
