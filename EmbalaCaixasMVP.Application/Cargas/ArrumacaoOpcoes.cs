using System.ComponentModel.DataAnnotations;
using EmbalaCaixasMVP.Arrumacao;

namespace EmbalaCaixasMVP.Application.Cargas;

public sealed class ArrumacaoOpcoes
{
    public const string Secao = "Arrumacao";
    /// <summary>Núcleos por cálculo de carga. Sem configuração, vale o padrão recomendado pelo módulo.</summary>
    [Range(1, 256)] public int LimiteNucleos { get; set; } = Opcoes.LimiteNucleosPadrao;
    /// <summary>Segundos para insistir nas combinações mais baratas que falharam sem prova de que são impossíveis. Zero desliga.</summary>
    [Range(0, 15)] public int SegundosInsistencia { get; set; } = 3;
    public TimeSpan Insistencia => TimeSpan.FromSeconds(SegundosInsistencia);
}
