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
