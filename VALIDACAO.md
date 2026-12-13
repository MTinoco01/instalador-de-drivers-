# Catálogo Microsoft integrado ao SCAN em 8 de dezembro de 2026

As nove etapas de validação passaram. O teste WPF confirmou que as duas consultas externas começam desmarcadas. A leitura local encontrou 191 dispositivos presentes e zero ofertas. Em pasta temporária, uma página simulada foi associada ao hardware no segundo SCAN e apareceu para revisão. A suíte também testou validade de 24 horas, respostas vazias, falhas e cache corrompido.

A conexão HTTPS ao site do Catálogo Microsoft foi bloqueada no ambiente de teste. A pesquisa pública real e a importação de um CAB remoto continuam sem confirmação nesta rodada. Nenhum driver foi instalado.

# Interface de 8 de dezembro de 2026

As nove etapas de Validar-Tudo passaram no Windows 10 x64. O teste WPF abriu a tela inicial, confirmou a opção online desligada, acionou o SCAN, conferiu os contadores e a busca, voltou à tela inicial e verificou o inventário e o bloqueio administrativo. O scanner e o PnPUtil concordaram em 190 instâncias presentes, 76 ausentes, uma com código 28 e nenhuma com código 43. A consulta local encontrou zero ofertas.

Em uma cópia temporária, duas ofertas simuladas para um dispositivo permitiram testar a contagem, os filtros e os botões Comparar e Ver oferta. A cópia protegida anterior foi preservada. O teste não instalou drivers.

# Validação no Windows 10 22H2 x64 em 7 de dezembro de 2026

## Resultado atual

A compilação nativa usa o MSBuild do Visual Studio e o SDK .NET 10. O SQLite carregado nos testes foi 3.54.1. O scanner e o PnPUtil concordaram em 188 instâncias presentes, 78 ausentes, uma com código 28 e nenhuma com código 43. Esses totais dependem dos dispositivos ligados durante a leitura.

A única instância com código 28 nessa leitura foi Synthetic Gamepad, enumerada por software. O inventário retornou o ID de hardware `SYNTHETICGamepad` e o compatível `SWD\Generic`, sem INF nem fornecedor. Esses dados não identificam com segurança o aplicativo de origem. A consulta offline ao Windows Update terminou sem ofertas. A disponibilidade online continua desconhecida. A prévia mostra a orientação no painel de detalhes e mantém alternativas em revisão quando falta o vínculo para backup.

A suíte cobre comunicação entre dois processos sem elevação, limites dos quadros IPC, três bancos com isolamento WAL, chaves estrangeiras, esquema futuro, recuperação após interrupção, arquivos ZIP malformados, cópia OEM e API local assinada. A retomada HTTP foi simulada com nove variações. O teste WPF abre uma cópia temporária da prévia, verifica a leitura, o filtro, a orientação e o bloqueio do auxiliar fora da pasta protegida.

A cópia instalada existe e seus 25 arquivos foram comparados com a publicação de referência. A conferência de permissões abrange a pasta e seus arquivos. A prévia permanece separada. Use `Validar-Tudo.cmd` para obter resultados atuais e `Testar-Auxiliar.cmd` para o diagnóstico que exige consentimento do Windows.

## Ainda sem comprovação nesta rodada

- Comunicação com o auxiliar efetivamente elevado.
- Criação de ponto de restauração, instalação, reinicialização e reversão reais.
- Download de uma oferta real pelo Windows Update e importação de um CAB remoto nesta rodada.
- Execução em Windows 11 e ARM64. Casos simulados de arquitetura não substituem o teste em equipamento compatível.
- Comparação integral com todas as regras do SRS/SDD e suporte a Linux.

## Histórico de versões anteriores

As notas abaixo descrevem etapas anteriores, inclusive ambientes sem SDK e testes que ainda não tinham sido executados na época.

## NativeBridge x64 validada em 7 de dezembro de 2026

O projeto usa MSVC v143 e C++20. O ajuste do argumento HWND em WinVerifyTrust mantém o modo sem interface. A publicação Release x64 terminou sem erros. A interface carregou dist/NativeBridge.dll no Windows 10 22H2 e gravou o inventário na pasta de dados compartilhada do projeto. A leitura encontrou 149 dispositivos presentes e 116 ausentes em 1,69 s, sem erros de leitura.

Os testes nativos verificaram as exportações, SHA-256 via BCrypt, rejeição de arquivo sem assinatura e abertura do monitor PnP. A aprovação não cobre instalação, rollback de driver, criação de ponto de restauração, isolamento real de um CAB, assinatura positiva ou ARM64. O auxiliar ainda precisa de provisionamento em laboratório.

## SQLite 3.54.1 publicado em 7 de dezembro de 2026

Os pacotes locais permitiram recompilar a interface, o catálogo, os testes e o auxiliar C#. A interface foi reaberta e carregou a mesma DLL SQLite da suíte, com SHA-256 idêntico. O inventário registrou 149 instâncias presentes e 116 ausentes, sem erros. Testar.cmd passou, incluindo cópia OEM, API local e recuperação WAL.

O diagnóstico deixou de apontar o SQLite. Ainda faltam as ferramentas de compilação C++, a ponte nativa, o provisionamento e os testes de alteração e restauração de drivers. As entradas abaixo registram versões anteriores.

## Pesquisa em lote no Windows 10

A janela publicada reconheceu 149 dispositivos presentes, dos quais 142 tinham IDs pesquisáveis. A seleção padrão reuniu 120 IDs únicos. A seleção ampliada reuniu 330 e voltou a 120 ao desmarcar a opção. Foi corrigida a atualização da contagem por automação. Nenhum ID real foi enviado neste teste.

Testar.cmd passou com os casos simulados de associação, deduplicação, falha parcial, pausa, cancelamento e retomada. O teste online com pacotes reais e a importação nativa continuam pendentes. Esta publicação usa a dependência anterior em uma compilação isolada, pois o acesso ao NuGet permanece bloqueado. O projeto principal mantém o alvo SQLite 3.54.1.

## Integração do catálogo e interrupção de gravação

O teste com oito consultas simultâneas reproduziu HTTP 503. O servidor agora aguarda a vez de assinar e gravar a revisão. Duas execuções consecutivas passaram com os binários publicados e bancos temporários. As quatro rotas tiveram assinatura verificada, incluindo release existente, bloqueio após revogação, persistência da chave e da revisão após reinício do servidor. Os testes também verificaram respostas 400, 403, 404, 413 e 415.

O encerramento de um processo gravador durante uma transação deixou o WAL para reabertura. O último estado confirmado permaneceu íntegro e a escrita parcial foi descartada. Isso não simula perda física de energia. A cópia temporária de um pacote OEM com dois arquivos passou na conferência e foi rejeitada após adulteração.

A correção da API e os testes publicados foram compilados em cópia isolada usando a dependência anterior disponível localmente. O executável continua com SQLite 3.49.1. A compilação com as dependências novas permanece bloqueada pela conexão ao NuGet.

## Atualização do SQLite preparada

O projeto passou a solicitar SQLite 3.54.1. A restauração pelo NuGet falhou com NU1301 por restrição de rede. A publicação instalada continua em 3.49.1. A compilação com as novas dependências e a execução da nova biblioteca permanecem pendentes.

Em uma cópia temporária com as dependências antigas disponíveis, os projetos C# compilaram, a suíte gerenciada passou e o teste de publicação recusou SQLite 3.49.1 com saída 2. Tests/Publicacao.ps1 verificou, em diretórios temporários, a preservação de Dados, a cópia anterior e a reversão após bloquear um arquivo. O teste não simula perda de energia.

## Windows 10 22H2 x64 · build 19045

A interface e o executor C# compilam com a mesma regra de plataforma. No PC de teste, a aba Backups reconheceu o Windows 10 como compatível e consultou os comandos locais do PnPUtil. A leitura registrou 149 dispositivos presentes e 116 ausentes, sem erros. A suíte passou, incluindo rejeição de INF exclusivo do Windows 11 no perfil 19045, limites de build e processo emulado.

A política também contempla builds cliente 19041 a 19044, Windows 11 e ARM64. Esses perfis foram avaliados por casos simulados. O teste local não instalou, removeu nem restaurou drivers. Permanecem pendentes a atualização do SQLite, a compilação C++, o provisionamento do auxiliar e a validação das mutações em laboratório. Linux ainda está fora desta implementação.

## Recuperação assistida e pré-verificação

O auxiliar C# e a publicação gerenciada x64 compilaram. O relatório na aba Backups leu o log Sistema no Windows 10 build 19045 e identificou SQLite 3.49.1, ausência da ponte nativa e falta de provisionamento. As seções anteriores abaixo registram ensaios históricos.

A suíte passou com 236 instâncias. Os testes usam banco temporário, verificam o bloqueio de restauração pendente e simulam uma falha de gravação ao concluir a restauração vinculada. Uma cópia temporária de pacote OEM real passou na validação e a adulteração foi rejeitada. Não houve instalação, reinicialização ou restauração real.

Ainda faltam atualizar o SQLite, compilar C++, provisionar em laboratório e testar fim a fim em Windows 11 x64 e ARM64. Validar especialmente perda de energia, reinício, log apagado, falha de rollback e encerramento do ponto de restauração. Não há recuperação automática no boot.

## Teste da edição com cópias locais

A interface x64 abriu no Windows 10 build 19045 e leu 236 instâncias em 1,36 s sem erros nesta geração. O teste com --managed --copy-test registrou o monitor PnP, rejeitou um arquivo sem assinatura, exportou temporariamente um pacote OEM real com dois arquivos, conferiu os hashes e rejeitou o ZIP após alteração de um byte. A pasta temporária foi descartada pelo teste. Não houve mudança de driver. Ainda faltam testes de hotplug físico, validação positiva de assinatura com rede, compilação C++ e operações administrativas em Windows 11.

# Validação atual da versão gerenciada

SDK .NET 10.0.404, Windows 10 x64. Compilados os projetos C# com as dependências oficiais. A interface publicada abriu pelo Abrir.cmd, mostrou as sete abas e persistiu 236 instâncias sem erros. Tests.exe --managed passou com Microsoft.Data.Sqlite real, incluindo catálogo, journal, INF, CAB, ZIP e comparação. A DLL C++ ficou fora desse teste.

A API em loopback respondeu a index, matches e revocations com envelopes assinados e retornou 404 para uma release ausente. Duas execuções com a mesma senha mantiveram a chave pública. O teste usou catálogo isolado vazio. O armazenamento CNG padrão falhou nesta sessão, por isso Catalogo.cmd usa a opção de senha.

Permanecem pendentes a integração online, o build C++, operações administrativas e validação em Windows 11 e ARM64. O relatório abaixo descreve o ensaio anterior à instalação do SDK.

# Estado de validação

## Executado localmente

- Windows 10 x64, build 19045. Janela portátil WPF aberta, varredura, seleção, detalhes e filtro de problemas testados. A leitura mais recente do teste da janela encontrou 236 instâncias, 190 presentes, 46 ausentes e uma com problema. Contagens variam com conexões.
- Na primeira etapa, comparação de conjuntos com PnPUtil sem divergências. WMI negado neste ambiente. O inventário principal funciona independentemente.
- Testes sintéticos de presença, códigos PnP, UTF-16, listas, comparação de versões, arquitetura, OEM, downgrade, revogações, assinatura ES256, expiração, adulteração, sequência IPC, rejeição de caminhos e compressão excessiva.
- Leitura de INF sintético real pela SetupAPI, CAB produzido pelo makecab, ZIP, importação idempotente, consulta de catálogo, revogação persistida, rollback transacional por falha induzida e reabertura do inventário.
- Verificação parcial de C# por Roslyn. Para os testes SQL foi usado temporariamente o SQLite do Windows com adaptador de teste. A ponte gerada, a DLL nativa e o carregamento de recursos do SDK ficaram fora desse ensaio. O adaptador não integra a distribuição.

## Pendências e limites

- O ambiente não possui SDK .NET, MSBuild C++ ou acesso ao NuGet. Não houve build integral, execução da API ASP.NET, teste da interface completa, compilação nativa ou homologação Windows 11 x64/ARM64. O pacote contém fontes. Somente o inventário portátil foi aberto e validado como aplicativo.
- Testar em VM a autenticação dos pipes, ACLs, AppContainer, ranking, assinatura de membros, restauração, rollback dirigido, falhas de energia, retomada HTTP e reinício. Nenhuma instalação, remoção, mudança de prioridade ou restauração foi executada no computador do usuário. Binários de desenvolvimento sem assinatura de distribuição.
- WUA, HTML do Microsoft Update Catalog, URLs de runtimes e downloads online exigem validação com rede. O crawler lê a primeira página. VC++ e DirectX exigem SHA-256 independente. O .NET compara SHA-512 oficial e registra SHA-256. Runtimes são baixados e verificados para análise, sem instalação automática.
- O catálogo local não fornece certificação WHCP por conta própria. Escopos OEM e dependências precisam de curadoria. Dependências e classes sensíveis são bloqueadas. Apenas pacotes isolados com um INF e um CAT SHA-256 entram no executor. Não há instalação em lote ou de wrappers EXE/MSI.
- A reconciliação é manual e conservadora. Não existe agente de boot. Uma interrupção durante a criação ou encerramento de um ponto pode exigir inspeção manual. A validação de revogações usa a publicação aprovada, sem distribuição externa de chaves ou rotação automática.
- A limpeza de ausentes requer backup e classe permitida. Diagnósticos de áudio, rede e vídeo são de leitura com atalhos para o Windows. Game Boost atua em um aplicativo por vez. Imagens WIM/VHD, intercâmbio offline entre máquinas, agendamento permanente e reparos avançados da seção 6 ainda não foram implementados.
- Antes de liberar mutações para uso pessoal, revisar a fronteira privilegiada e concluir a matriz física de testes do SRS. A proteção de restauração do Windows pode recusar um ponto novo. O fluxo deve permanecer bloqueado nesse caso.



## Consulta de drivers no Windows Update

Na versão gerenciada x64, a publicação offline e a suíte de testes passaram. Os testes simulam IDs completos e parciais, dispositivos ausentes, revisões distintas, versões ambíguas e datas anteriores. Na interface, a consulta ao cache e a pesquisa online pelo botão de Dispositivos concluíram sem ofertas em 06/12/2026. O inventário registrou 189 dispositivos presentes e zero erros. Ainda falta validar uma oferta real com download e indexação, além da execução em ARM64.

## Pesquisa por dispositivo no catálogo Microsoft

A publicação gerenciada x64 e a suíte passaram. A janela abriu pelo inventário com o ID do dispositivo selecionado e a extração de CAB desabilitada. Os testes simulados cobrem páginas vazias e desconhecidas, agrupamento por GUID, falhas parciais, cancelamento e codificação do ID. A rede bloqueou a conexão HTTPS de teste com o catálogo. A resposta real do site e a importação de CAB permanecem sem validação nesta máquina.
