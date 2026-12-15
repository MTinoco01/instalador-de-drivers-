# Atualizador para Windows 10 e 11

## Aparência e jogos

- **Configurações | Aparência** permite escolher o fundo e o destaque, acompanhar a cor do Windows ou informar RGB e hexadecimal. O brilho e a escala mudam ao mover as barras. A escala se adapta ao espaço da janela. Digite um nome em **Meus temas** e use **Salvar tema** para reutilizar a combinação.
- O início mostra as últimas 30 amostras de uso e a data da última verificação concluída. Uma consulta com fontes indisponíveis recebe a indicação **Parcial**. Os gráficos pausam quando o início fica oculto.
- Os cartões do Game Booster priorizam favoritos e partidas recentes. Clique no cartão para abrir o perfil. As capas vêm do arquivo escolhido, do cache local da Steam ou de imagens reconhecidas na pasta do jogo. Na ausência de capa, o cartão mostra um controle.
- Abra **Ctrl + Alt + G | Ajustes | Fundo e métricas** para selecionar os dados e testar fundos. **Vidro** usa um degradê translúcido. **Sem fundo** mantém as alças durante a edição e oculta a moldura ao voltar ao jogo. Para recuperar a seleção original, use **Restaurar métricas do modo**. Segure Shift ao arrastar para ignorar o encaixe nas bordas e nos painéis.
- A tela de abertura e as transições respeitam a preferência de animações do Windows. Durante uma partida, a interface reduz efeitos e oculta os avisos flutuantes comuns. A central de notificações continua disponível.

## Comece pelo SCAN

Abra **Abrir.cmd** e clique em **SCAN**. A lista reúne as fontes por dispositivo e mostra **Instalada**, **Mais recente** e a ação na mesma linha. As atualizações aparecem primeiro. O campo **Buscar** aceita nome, identificador da instância, fornecedor e versão. **Novo scan** repete a busca.

- **Atualizar** aparece para versões superiores com ID de hardware exato, fornecedor correspondente e sem indicação de data anterior. A edição protegida confere o pacote antes de pedir autorização administrativa. A prévia não instala drivers e oferece acesso às atualizações opcionais do Windows para ofertas do Windows Update.
- **Verificar** pede confirmação para baixar e analisar um pacote cujo título não basta para confirmar a compatibilidade. Se houver uma versão aplicável, a lista é atualizada para nova conferência.
- **Detalhes** mostra o estado do dispositivo e orientações conforme o código do Windows. Abra **Detalhes técnicos** para copiar o identificador da instância e a mensagem de diagnóstico. No código 28, **Abrir Windows Update** leva às atualizações opcionais. **Sem oferta** significa que a busca não identificou versão mais recente nas fontes consultadas. Uma busca parcial pode deixar ofertas de fora.

Acesse **Configurações | Ferramentas de drivers** para abrir as consultas individuais, comparar alternativas em **Resultados** ou importar pacotes em **Fontes**. A prévia tem catálogo próprio. A cópia administrativa instalada permanece na versão anterior.

### Atualizar vários drivers

Depois do scan, **Atualizar todos** exibe as versões de origem e destino em uma única confirmação. Na prévia, **Preparar atualizações** baixa e verifica ofertas elegíveis do Windows Update. A ação só aparece quando há candidatos. A classificação indica a prioridade de revisão e se o pacote já foi validado no catálogo. Pacotes piloto, incompatibilidades e itens de risco elevado ficam para revisão individual.

Na edição protegida, cada instalação passa pelo auxiliar administrativo, com autorização do Windows, backup e ponto de restauração. Uma falha ou pedido de reinicialização interrompe a fila. Se a extração isolada falhar, confira a etapa e o código em **Detalhes técnicos**. O aplicativo mantém o isolamento e interrompe o uso desse pacote.

### Game Booster e Saúde

- Use **Monitoramento ultraleve** para reduzir a frequência das leituras. Em **Partidas e relatórios**, confira FPS médio, 1% low e possíveis gargalos. A estabilidade é a razão entre 1% low e FPS médio, limitada a 100%. A comparação automática precisa de duas partidas de pelo menos um minuto com dados de quadros em cada um de dois perfis. O cálculo considera também temperatura, pressão de memória e potência quando disponíveis.
- Em **Overlay e painel compacto**, escolha fonte, cor, transparência e apresentação em uma linha. Segure Shift ao mover para ignorar o encaixe. FPS depende de captura de quadros e ping depende de uma medição de rede ativa. **N/D** indica leitura indisponível.
- **Saúde | Verificar saúde** estima a nota com os dados disponíveis. RAM, espaço livre e telas azuis pesam até 20 pontos cada. Temperaturas de CPU e GPU, falhas de aplicativos e atrasos na inicialização pesam até 10 cada. Os eventos abrangem os últimos sete dias. A nota é proporcional à soma dos pesos disponíveis.
- **Notificações** reúne até 40 avisos da sessão. Em **Configurações**, escolha o fundo e a cor de destaque. O SCAN, a navegação, os controles e o overlay acompanham a seleção. A barra de título permanece preta. Para usar a mesma cor no texto de FPS, escolha **Cor do tema** em **Overlay e painel compacto**.

### Pesquisar na internet por dispositivo

**Pesquisa online** começa marcada. A consulta externa só é iniciada ao clicar em **SCAN** ou **Novo scan**. Desmarque para limitar a busca ao inventário, aos pacotes e aos caches locais.

- **Windows Update online** consulta as ofertas do serviço configurado no Windows. Sem essa opção, o programa consulta o cache do Windows.
- **Catálogo Microsoft por dispositivo** envia à Microsoft o primeiro ID de hardware válido de cada dispositivo presente. IDs repetidos geram uma única consulta. A busca lê a primeira página por ID. Para consultar IDs adicionais ou forçar uma atualização, abra **Catálogo Microsoft** no resumo.
- As respostas bem-sucedidas, inclusive as vazias, ficam em `Dados\ConsultasMicrosoft` por até 24 horas na prévia. A consulta local pode reaproveitá-las. Falhas e consultas interrompidas ficam separadas de uma resposta vazia. Após três falhas consecutivas, a pesquisa em lote pausa.

Em **Configurações | Ferramentas de drivers**, abra **Catálogo Microsoft** ou **Windows Update** para consultar outras ofertas e indexar uma alternativa manualmente.

Uma ocorrência no site é uma pista. A comparação local usa o INF, os identificadores, a arquitetura, a versão do Windows, as restrições OEM e as revogações disponíveis. Um candidato ainda precisa das verificações de assinatura e backup antes da instalação. O programa não espelha todo o catálogo nem consulta agregadores comerciais. O formato do site pode mudar.
### Consulta multifonte

Com **Pesquisa online** marcada, a busca de metadados dos fabricantes ocorre em paralelo com o Windows Update e o Catálogo Microsoft. Em **Fontes | Fabricantes**, a consulta pode ser executada separadamente. A detecção usa os IDs do inventário, o fabricante e modelo do computador e o modelo da CPU. A consulta externa usa páginas de produto ou códigos de modelo e sistema, sem enviar número de série ou identificador da instância.

- Acer Nitro AN515-43 e AMD Ryzen 7 3750H usam as páginas específicas desses modelos. NVIDIA GeForce usa a relação de produtos e exige um identificador único para o nome da GPU. Outros modelos e marcas podem apresentar somente um atalho de suporte.
- O cache local em Fabricantes vale 24 horas. Uma falha mantém os dados anteriores com a data da consulta. Referências offline são exemplos reais de versões publicadas, sem garantia de serem as mais recentes. A lista da Acer pode incluir componentes de outras configurações do mesmo modelo.
- As referências dos fabricantes ficam em **Fontes**. Versões comerciais de software e versões de drivers no Windows podem usar numerações diferentes.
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

Em **Saúde**, **Gerar diagnóstico** resume adaptadores, áudio, vídeo e runtimes registrados. A inspeção PE lê importações normais e tardias sem executar o jogo. Uma DLL não localizada nas pastas consultadas pode ser resolvida pelo Windows de outra forma. A remoção de instância ausente é individual e protegida pelas mesmas exigências de recuperação.

## Game Booster

Abra o ícone do controle. Selecione um jogo aberto ou use Desempenho para esperar o próximo jogo reconhecido. O perfil Leve atua somente nos aplicativos marcados. Equilibrado prioriza o jogo. Econômico e Desempenho dependem de planos disponíveis no Windows. Extremo inclui os aplicativos sugeridos. Inteligente avalia bateria, ocupação da CPU e memória na ativação. Personalizado permite selecionar prioridade e energia. Só medir registra a partida sem mudar o sistema.

### Biblioteca e automação

A busca lê os manifestos da Steam e Epic e pastas padrão de XboxGames, GOG Games e Riot Games. Use Adicionar EXE para outros jogos ou para distinguir o jogo do inicializador. Um cadastro manual tem preferência sobre a pasta. Escolha um jogo, ajuste o perfil, marque a ativação automática se desejar e use Salvar perfil. O programa precisa continuar aberto, inclusive na bandeja. A detecção procura janelas com prioridade normal e acesso permitido na sessão atual. O perfil automático restaura os ajustes quando a janela monitorada encerra. Após um encerramento inesperado, use Restaurar sessão na mesma prévia.

A opção de silenciar notificações altera a preferência de notificações do usuário durante a sessão. A aplicação imediata depende do Windows. Não silencia chamadas e sons internos dos jogos. Fechar janelas, parar o Docker Desktop e desligar o WSL são comandos manuais independentes. Salve seu trabalho antes. O controle de inicialização abrange entradas Run do usuário e persiste após o jogo.

### Medições e limites

O painel flutuante é uma janela sobreposta, destinada a jogos em janela ou sem bordas. Não injeta código no jogo. O programa lê o uso do sistema e consulta a primeira GPU NVIDIA diretamente pela NVML, com nvidia-smi como alternativa. Para temperatura da CPU, procure manter aberto um monitor compatível com WMI, como Libre Hardware Monitor, antes de iniciar o programa. Alertas aparecem a partir de 90 °C na CPU ou 85 °C na GPU. São referências de monitoramento.

O FPS tenta primeiro o PresentMon com saída CSV v1. Se o FPS não aparecer durante uma partida, clique em **Autorizar FPS** no Game Booster. O Windows pede autorização para FpsWorker.exe, o auxiliar nativo de captura. A interface continua sem privilégios administrativos. O auxiliar verifica o PID e a hora de início do jogo, lê eventos de apresentação DXGI ou Direct3D 9 e envia apenas os intervalos entre apresentações ao aplicativo. Essa métrica estima a taxa de apresentação do jogo, que pode diferir da taxa exibida no monitor. Jogos com outras APIs podem não emitir esses eventos. O auxiliar encerra com o jogo ou ao restaurar a sessão ou sair do programa. A autorização não altera os grupos da conta. Se a permissão for recusada, a otimização permanece ativa. Se não houver dados, use Analisar CSV do PresentMon no histórico. O importador considera o primeiro processo e cadeia de apresentação com quadros válidos. Para FPS médio, o programa divide mil pelo tempo médio de quadro em milissegundos. O 1% low usa a média do 1% de quadros mais lentos, a partir de cem amostras. O frametime ao vivo considera até 120 quadros recentes. Compare partidas com o mesmo jogo, fase, resolução e qualidade gráfica. O histórico compara a última sessão do tipo oposto quando ambas têm FPS. Perfis e histórico ficam no arquivo games.json na pasta de dados da versão utilizada.

O teste de rede envia até 20 solicitações ICMP ao destino escolhido. O jitter é a média das diferenças absolutas entre respostas sucessivas. As taxas de tráfego são agregadas nas interfaces com gateway. Aplicativos conectados mostra contagens TCP IPv4. Para bytes por processo, use Tráfego por processo e abra Rede no Monitor de Recursos.

### Painel, perfil Inteligente e benchmark

Ctrl + Alt + F8 alterna o painel com o programa aberto. Em **Ferramentas e preferências | Overlay e painel compacto**, escolha conteúdo, canto do monitor principal, tamanho, cor, opacidade e gráfico. A detecção de tela inteira usa as dimensões da janela em primeiro plano e não distingue tela exclusiva de janela sem bordas.

O perfil Inteligente reduz temporariamente a prioridade dos aplicativos sugeridos após três leituras seguidas sob pressão e a restaura após seis leituras de recuperação. Os aplicativos marcados manualmente seguem a escolha da sessão. O alerta de crescimento da memória privada mostra uma tendência e não confirma vazamento.

Grave o mesmo trecho com Só medir e com o perfil escolhido. Compare no Benchmark. A contagem de quadros acima de 50 ms por minuto usa a duração da sessão inteira. Se a captura começar tarde, a taxa pode ser subestimada. Para preservar o histórico, encerre a sessão e feche a prévia antes de gerar outra. A compilação de prévia copia games.json da versão anterior, sem importar uma sessão ativa.

### Saúde e limpeza

Verificar saúde consulta o Windows e os sensores disponíveis. O aviso de espaço aparece abaixo de 10 GiB livres. Ver consumo por aplicativo agrupa por nome e mede uma amostra curta de CPU e memória residente.

Feche o aplicativo correspondente antes de calcular o espaço de uma categoria. Confirme apenas após revisar a lista. A limpeza exclui permanentemente os arquivos da prévia que ainda correspondem à verificação de tamanho e data. Cada consulta examina até 50 mil arquivos, com até seis níveis de subpastas para caches. Downloads é apenas para consulta. Apagar shaders pode causar travamentos temporários durante a recompilação.

### Central de jogos e análise da sessão

Na Central de jogos, escolha um título, defina uma capa local se desejar e use Jogar com Boost. O perfil salvo tem prioridade sobre o perfil da tela. Para jogos identificados pela pasta, escolha o executável real. O Booster aguarda essa janela por até dois minutos. Para jogos que exigem um inicializador próprio, abra pela loja com o perfil automático ativado. Favoritos aparecem primeiro. O tempo registrado soma as sessões mantidas no histórico local, limitado a 150 registros. O programa procura novas instalações a cada dois minutos enquanto esta página estiver aberta e o Booster estiver inativo.

Competitivo usa Alto desempenho e reduz a prioridade das janelas sugeridas. Nos perfis que ativam Alto desempenho, três leituras seguidas com temperatura elevada ou limitação térmica da GPU acionam Equilibrado. O retorno exige 15 leituras abaixo de 82 °C na CPU e 77 °C na GPU, com os sensores que motivaram a troca disponíveis. Uma troca manual de plano interrompe o ajuste. O programa não modifica tensão, curva das ventoinhas nem limites do firmware.

Expanda uma partida no Histórico para ler as recomendações locais, ver até 180 amostras e conferir os seis intervalos com mais quadros acima de 50 ms. O diagnóstico usa heurísticas e pode incluir telas de carregamento. CPU, GPU, RAM e disco são medições do sistema. O indicador de segundo plano agrega processos por nome a cada seis segundos. O pico de potência é da GPU monitorada. Os extremos de FPS são instantâneos, calculados por quadro. O 0,1% low usa mil dividido pela média dos tempos do milésimo mais lento da captura e exige pelo menos mil quadros.

### Rede e manutenção

O monitor contínuo usa as últimas 60 amostras do destino escolhido. O histórico local guarda 30 resultados e mostra os cinco mais recentes. O teste DNS consulta o resolvedor configurado. A ação de QoS pede autorização do Windows para solicitar uma política DSCP 46 temporária no ActiveStore para o executável da partida. O auxiliar acompanha o processo e remove a política ao encerrar a sessão normalmente. A rede pode ignorar a marcação. O controle de downloads lista transferências BITS do usuário. Retome manualmente as transferências pausadas.

A análise de pastas é somente leitura. A comparação de duplicados verifica o SHA-256 de arquivos de mesmo tamanho a partir de 1 MiB, com orçamento de leitura de 8 GiB. A revisão semanal opcional exige o aplicativo aberto e avisa quando chega a hora de revisar os temporários. A exclusão sempre exige confirmação. A lista de jogos sem uso recente considera apenas o histórico capturado pelo programa.

Em Configurações, a inicialização na bandeja fica vinculada à versão selecionada. Ao trocar de prévia, habilite novamente na nova versão. A importação de perfis depende da detecção prévia dos jogos e mantém a ativação automática desativada nos itens importados. O registro de falhas das operações fica em erros.log na pasta de dados.

### Distribuição MSIX

Empacotar.ps1 usa o SDK Windows 10.0.26100.0 e a publicação nativa validada. O parâmetro -Preview usa a prévia atual. Sem certificado, o pacote gerado serve apenas para validar a montagem. Para distribuição, informe -Version com quatro componentes, -Certificate com a impressão digital do certificado de assinatura de código do usuário e -BaseUri com o endereço HTTPS da pasta de publicação terminado em barra. Após verificar a assinatura, o script gera o arquivo GameBooster.appinstaller para checar atualizações na abertura em intervalos de 24 horas. Publique ambos no mesmo endereço, mantenha a identidade do editor e incremente a versão a cada lançamento. A instalação exige o runtime .NET Desktop 10. A remoção do MSIX usa Aplicativos instalados do Windows. A instalação do auxiliar privilegiado para drivers continua separada.

### Autopilot e diagnóstico de encerramento

O Autopilot é optativo e acompanha as janelas dos jogos da Central enquanto o programa estiver aberto. Perfis automáticos salvos têm preferência. O Autopilot considera bateria, temperatura e margem de memória. Para comparar perfis, usa até 24 partidas recentes do mesmo jogo. Exige duas sessões de pelo menos um minuto com FPS médio e 1% low em cada um de dois perfis. A classificação pondera estabilidade em 65% e média em 35%, limita o benefício à meta de FPS e desconta pontos por calor. Cenas e configurações diferentes podem alterar o resultado. Sem amostras suficientes, a sugestão inicial é Inteligente em condições normais.

Ao fechar um jogo, o programa procura indícios de falha em eventos recentes de Aplicativo e Sistema. O relatório associa o executável à janela temporal, com amostras disponíveis dos últimos 60 segundos. Encerrar à força pode produzir um código anormal. Eventos próximos não demonstram causalidade. Ao reabrir a mesma versão, a recuperação verifica o proprietário do registro de sessão antes de desfazer mudanças pendentes. Se a recuperação não for possível, use Restaurar sessão.

### Gráficos e segundo plano

Na Central, selecione a meta de 60, 90, 120 ou 144 FPS. As capas da Steam usam o cache local. A análise de DLSS, FSR e XeSS identifica nomes de bibliotecas. A medição de GPU em uso associa os contadores gráficos do processo aos identificadores dos adaptadores. A análise de GameUserSettings.ini grava um arquivo .bak junto do original. Faça os ajustes gráficos no próprio jogo.

Em Aplicativos e Windows, o diagnóstico mostra potenciais sobreposições, Modo de Jogo e margem de memória. A pausa do OneDrive é manual na bandeja. Para suspender uma janela compatível, marque antes de ativar e confirme a suspensão durante a sessão. Essa opção é limitada aos navegadores listados no aplicativo, Spotify e VLC. O auxiliar solicita a retomada ao restaurar, ao fechar a conexão com o Booster ou após 15 minutos. Evite suspender chamadas ou transferências. Não encerre à força o auxiliar de pausa.

A tela inicial exibe indicadores de CPU, GPU e RAM e pausa as leituras quando está oculta. Configurações permite escolher a cor de destaque. Modo flutuante mostra o resumo e envia a janela principal à bandeja. Clique duas vezes no ícone para voltar.

### Overlay integrado ao Game Booster

Use **Overlay** no Game Booster ou **Ctrl + Alt + G**, inclusive na bandeja. Desempenho e Game Booster aparecem na primeira abertura. Os ícones da barra mostram ou ocultam os seis painéis. Clicar no fundo mantém a edição aberta.

Arraste o título para mover um painel, inclusive para além das bordas. Arraste qualquer lateral ou canto para ajustar o tamanho. A seta circular recupera painéis fora da tela e restaura a organização inicial. A posição, o tamanho, a visibilidade e a fixação ficam no arquivo de perfil por jogo.

Use o alfinete e pressione **Esc** ou **Ctrl + Alt + G** para voltar ao jogo. Os painéis fixados permanecem visíveis e os cliques passam para o jogo. Em **Ajustes**, escolha **Só FPS**, **Resumo**, **Completo** ou **Uma linha**. A mudança aparece durante a edição. Cada visualização guarda suas dimensões. **Resumir painéis fixados** mostra uma prévia dos painéis compactos. Use a seta no título para abrir os controles temporariamente. **Ctrl + Alt + F8** alterna o painel compacto separado.

Em **Ajustes da sessão**, selecione **Mostrar painéis fixados ao iniciar o jogo** e salve o perfil. Sem painéis fixados, o programa usa o painel compacto. A tela cheia exclusiva pode ocultar o overlay. Prefira jogos em janela ou sem bordas.

No painel Game Booster, escolha a janela e o perfil antes de ativar. Para trocar o perfil ativo, restaure a sessão e ative o novo perfil. O gráfico usa até 120 intervalos reais entre quadros. A disponibilidade de FPS depende da captura. O mixer usa a saída de áudio padrão do Windows. O mixer atualiza a lista automaticamente quando está livre. O resumo fixado de áudio mostra o volume da saída padrão. O controle de rede compartilha o teste do Game Booster e só envia solicitações de ping quando iniciado manualmente. O destino medido é o informado no campo de rede.
