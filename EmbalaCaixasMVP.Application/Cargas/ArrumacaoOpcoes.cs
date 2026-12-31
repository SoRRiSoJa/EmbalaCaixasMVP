using System.ComponentModel.DataAnnotations;
using EmbalaCaixasMVP.Arrumacao;

namespace EmbalaCaixasMVP.Application.Cargas;

public sealed class ArrumacaoOpcoes
{
    public const string Secao = "Arrumacao";
    /// <summary>Núcleos por cálculo de carga. Sem configuração, vale o mínimo recomendado pelo módulo.</summary>
    [Range(1, 256)] public int LimiteNucleos { get; set; } = Opcoes.LimiteNucleosPadrao;
}
