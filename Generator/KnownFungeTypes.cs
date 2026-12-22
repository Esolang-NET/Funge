using Esolang.Generator;
using Microsoft.CodeAnalysis;

namespace Esolang.Funge.Generator;

readonly struct KnownFungeTypes(Compilation compilation)
{
    public INamedTypeSymbol? IFingerprint { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFingerprint");
    public INamedTypeSymbol? IFungeExecutionContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeExecutionContext");
    public INamedTypeSymbol? IFungeInstructionPointerContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeInstructionPointerContext");
    public INamedTypeSymbol? IFungeInstructionPointerLifecycle { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeInstructionPointerLifecycle");
    public INamedTypeSymbol? IFungeStackContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeStackContext");
    public INamedTypeSymbol? IFungeInputContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeInputContext");
    public INamedTypeSymbol? IFungeOutputContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeOutputContext");
    public INamedTypeSymbol? IFungeCancellableInputContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeCancellableInputContext");
    public INamedTypeSymbol? IFungeCancellableOutputContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeCancellableOutputContext");
    public INamedTypeSymbol? IFungeVectorContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeVectorContext");
    public INamedTypeSymbol? IFungeSpaceContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeSpaceContext");
    public INamedTypeSymbol? IFungeStorageOffsetContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeStorageOffsetContext");
    public INamedTypeSymbol? IFungeRandomContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeRandomContext");
    public INamedTypeSymbol? IFungePositionContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungePositionContext");
    public INamedTypeSymbol? IFungeSemanticsContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeSemanticsContext");
    public INamedTypeSymbol? IFungeModeContext { get; } = compilation.GetBestTypeByMetadataName("Esolang.Funge.IFungeModeContext");
}
