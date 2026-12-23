"""What every loader gets: the manifest, the output folder, and the Azure resource names (read on first use)."""

from __future__ import annotations

from dataclasses import dataclass, field
from pathlib import Path

from .manifest import Manifest, load_manifest
from .targets import DeploymentOutputs, read_deployment_outputs


@dataclass
class LoaderContext:
    output_directory: Path
    resource_group: str | None
    parameter_file: Path
    _manifest: Manifest | None = field(default=None, init=False)
    _outputs: DeploymentOutputs | None = field(default=None, init=False)

    @property
    def manifest(self) -> Manifest:
        if self._manifest is None:
            self._manifest = load_manifest(self.output_directory)
        return self._manifest

    @property
    def outputs(self) -> DeploymentOutputs:
        if self._outputs is None:
            self._outputs = read_deployment_outputs(self.resource_group, self.parameter_file)
        return self._outputs
