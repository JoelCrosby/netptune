using System.ComponentModel.DataAnnotations;

namespace Netptune.Core.Models.Options;

public class NetptuneDataOptions
{
    [Required]
    public string ConnectionString { get; set; } = null!;

    public bool EnsureCreatedOnStartup { get; set; } = true;
}
