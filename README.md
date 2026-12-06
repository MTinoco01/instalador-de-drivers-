# Atualizador local de drivers para Windows

## Etapa 1 · Inventário PnP

A solução lê o inventário local e compara duas gerações. A interface usa o token de quem a abriu (`asInvoker`). Execute em uma sessão comum. Não há download de drivers, abertura de porta, instalação, agendamento ou solicitação de UAC nesta etapa.

| Projeto | Responsabilidade atual |
| --- | --- |
| `Ui` | WPF, busca, filtros, detalhes, leitura anterior, monitoramento e consulta opcional ao WMI |
| `Core` | Scanner, interpretação de propriedades, modelos, SQLite e gravação atômica de estado e journal |
| `NativeBridge` | DLL C++20 com ABI C para notificações de interfaces e da instância selecionada |
| `InstallerWorker` | Executável reservado. Recusa execução com código 2. Sem IPC ou privilégios |
| `CatalogService` | Projeto ASP.NET Core. Inicializa o catálogo e encerra. A API e a ingestão pertencem à Etapa 2 |
| `Tests` | Casos sintéticos, integração Windows, validação SQL e comparação com PnPUtil |

## Experimentar o scanner agora

No PowerShell 7.6 ou superior, a partir desta pasta, execute os comandos abaixo. O primeiro mostra apenas problemas ativos. O segundo permite consultar todas as propriedades. O terceiro compara as instâncias com a ferramenta do Windows. Se editar os arquivos C#, abra uma nova sessão para recompilar os tipos.

```powershell
.\Scan.ps1 -ProblemsOnly
$scan = .\Scan.ps1 -AsObject
$scan.Devices | Where-Object ActiveProblem -eq 28 | Format-List *
.\Tests\Compare-Pnp.ps1
```

Esse caminho compila o scanner C# em memória. Não carrega a DLL de notificações, o WMI ou o SQLite. É uma leitura pontual. IDs de instância e detalhes de hardware podem identificar o computador. Evite publicar o resultado bruto.

## Compilar e abrir o aplicativo

Use Windows 11 x64 ou ARM64, SDK .NET 10 LTS com suporte a desktop, MSBuild atualizado com ferramentas de C++ para desktop e Windows SDK. Para ARM64, inclua as ferramentas MSVC dessa arquitetura. Visual Studio ou Build Tools com esses componentes atende à compilação nativa. A primeira restauração precisa dos pacotes públicos NuGet ou de uma fonte local que já os contenha. A varredura funciona offline.

```powershell
.\build.ps1 -Arch x64 -Run
# Em ARM64
.\build.ps1 -Arch ARM64 -Run
```

O script compila a DLL antes dos projetos gerenciados, copia a DLL para Ui e Tests e executa os testes na arquitetura correspondente. Na compilação cruzada, execute Tests.exe no destino. Também é possível abrir `Atualizador.sln`, selecionar Release e a plataforma e compilar a solução inteira com MSBuild do Visual Studio. O projeto C++ depende dos targets do Visual Studio. Para distribuição dependente do framework, instale o .NET Desktop Runtime 10 da arquitetura de destino e mantenha a pasta de saída completa, inclusive as bibliotecas nativas do SQLite.

Saída típica em `Ui\bin\x64\Release\net10.0-windows\win-x64\Ui.exe`. O aplicativo de desenvolvimento não tem assinatura de distribuição.

## Como o scanner decide o estado

1. A UI registra notificações de interfaces antes da coleta. O callback C++ incrementa um contador atômico. A UI agrupa eventos por um segundo, observa a instância selecionada e repete a leitura completa a cada cinco minutos. Se o monitor falhar, informa a limitação e mantém a leitura periódica.
2. O Core usa P/Invoke direto com SafeHandle para SetupAPI e CfgMgr32. Cada geração abre dois conjuntos independentes com `DIGCF_ALLCLASSES` e `DIGCF_ALLCLASSES | DIGCF_PRESENT`. Une os IDs de instância com comparação ordinal sem distinguir caixa.
3. As leituras respeitam bytes e caracteres, verificam tipo, tamanho e terminadores, limitam cada propriedade a 1 MiB e repetem no máximo cinco vezes. Hardware e Compatible IDs têm fallback SPDRP. O snapshot preserva listas originais, posição e chave canônica sem cortar REV, SUBSYS ou MI.
4. O vínculo inclui INF publicado, seção, fornecedor, ID correspondente, rank, versão e FILETIME. A data civil é extraída em UTC. Fabricante, classe, serviço, contêiner, pai, localização, sinal de ocultação e arquitetura nativa ficam separados. Os filhos podem ser relacionados pelo ID do pai. Um campo ausente permanece nulo ou com lista vazia. Sources indica as propriedades obtidas.
5. Somente CONFIGRET de sucesso com DN_HAS_PROBLEM ativa um código CM_PROB. O código 28 indica instalação ausente ou malsucedida. O 43 indica falha relatada e exige investigação. O 22 é desabilitado. A ausência isolada de DN_STARTED não gera problema. NTSTATUS, CONFIGRET, WIN32 e erros de dados permanecem separados.
6. Divergências de presença, alterações relevantes ou notificações durante a coleta tornam a presença indeterminada. A UI tenta mais uma leitura. A diferença entre conjuntos é uma observação temporal, insuficiente para autorizar limpeza. A UI exibe mudanças de vínculo, presença e problema nas instâncias da geração atual.
7. A consulta WMI é opcional, em lote e em segundo plano. Preserva fontes, horários, duplicatas e erros apenas na sessão. O prazo limita a espera da UI. Uma chamada COM já em andamento pode terminar depois. WMI nunca substitui a leitura de vínculo nem comprova WHQL.

## Dados e limites de confiança

Os arquivos em `Core/Sql` são migrações incorporadas. As oito tabelas e os dois índices de catálogo e as cinco tabelas operacionais reproduzem a seção 3.1. As conexões usam WAL, foreign_keys, synchronous FULL, espera de 5 s e comandos parametrizados preparados. application_id e user_version distinguem o banco e a versão. A migração inicial é transacional.

| Arquivo | Uso |
| --- | --- |
| `%LocalAppData%\Atualizador\catalog.db` | Catálogo vazio nesta etapa |
| `%LocalAppData%\Atualizador\inventory.db` | Dez últimas gerações do usuário em JSON. Cache sem autoridade para instalação |
| `%LocalAppData%\Atualizador\Logs\scan.jsonl` | Contagens, tempos e geração. Rotação em 1 MiB, uma cópia anterior |
| `operations.db` | Schema e repositório implementados. O teste cria uma cópia temporária. A UI nunca abre o banco privilegiado |

O destino operacional futuro é `%ProgramData%\Atualizador\State\operations.db`. O executor deverá provisionar a raiz protegida e verificar ACLs e redirecionamentos antes de abri-la. Não reutilizar um banco do usuário como estado privilegiado. A implementação atual grava rascunho, revisão, aprovador e evento na mesma transação, rejeita transições inválidas e impede repetição direta de uma mutação interrompida. Esse componente interno modela persistência. Autenticação, reconciliação por observação, backup, restauração e execução de mutações são trabalho da Etapa 3.

## Verificação

Confira [VALIDACAO.md](VALIDACAO.md) para resultados e pendências. O teste SQL independente pode ser executado com Node 24 usando `node Tests/schema.mjs`. Node não é dependência do aplicativo.
