"""Reads the Azure resource names from the infra parameter file (infra/main.bicepparam), builds the endpoints
from them the same way infra/main.bicep does, and runs the other Azure CLI commands the loaders need."""

from __future__ import annotations

import json
import shutil
import subprocess
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from .common import LoaderError, log

# The environment variable that gives the resource group of the Azure resources when --resource-group is not
# given. Only cosmos --max-throughput needs the resource group.
RESOURCE_GROUP_VARIABLE = "NORTHPOLE_RESOURCE_GROUP"
DEFAULT_PARAMETER_FILE = Path(__file__).resolve().parents[2] / "infra" / "main.bicepparam"


@dataclass(frozen=True)
class DeploymentOutputs:
    """The names and endpoints of the Azure resources, with the same keys as the infra/main.bicep outputs."""
    resource_group: str | None
    source: str
    values: dict[str, str]

    def require(self, name: str) -> str:
        value = self.values.get(name)
        if not value:
            raise LoaderError(f"{self.source} gives no value for '{name}'.")
        return value

    def require_resource_group(self) -> str:
        if not self.resource_group:
            raise LoaderError(f"The resource group isn't set. Pass --resource-group, or set the "
                              f"{RESOURCE_GROUP_VARIABLE} environment variable.")
        return self.resource_group


def az(*arguments: str, what: str) -> Any:
    """Runs an Azure CLI command with JSON output, in the subscription that `az account show` reports. ``what``
    describes the command for the error message."""
    executable = shutil.which("az")
    if executable is None:
        raise LoaderError("The Azure CLI (az) isn't on PATH.")
    result = subprocess.run([executable, *arguments, "--output", "json"], capture_output=True, text=True,
                            check=False)
    if result.returncode != 0:
        raise LoaderError(f"Couldn't {what}:\n{result.stderr.strip()}")
    return json.loads(result.stdout) if result.stdout.strip() else None


def read_deployment_outputs(resource_group: str | None, parameter_file: Path) -> DeploymentOutputs:
    """Builds the parameter file with `az bicep build-params`, which also gives the template's defaults, such as the
    Cosmos DB database and container names."""
    if not parameter_file.is_file():
        raise LoaderError(f"The parameter file {parameter_file} doesn't exist.")
    built = az("bicep", "build-params", "--file", str(parameter_file), "--stdout",
               what=f"build the parameter file {parameter_file}") or {}
    parameters = {name: value.get("defaultValue")
                  for name, value in json.loads(built["templateJson"]).get("parameters", {}).items()}
    parameters.update({name: value.get("value")
                       for name, value in json.loads(built["parametersJson"]).get("parameters", {}).items()})
    return DeploymentOutputs(resource_group, parameter_file.name, endpoints(parameters))


def endpoints(parameters: dict[str, Any]) -> dict[str, str]:
    """The values that the infra/main.bicep outputs give, built from its parameters, for the Azure public cloud."""
    def get(name: str) -> str:
        return str(parameters.get(name) or "")

    cosmos, storage, sql = get("cosmosAccountName"), get("storageAccountName"), get("sqlServerName")
    return {
        "cosmosAccountName": cosmos,
        "cosmosAccountEndpoint": f"https://{cosmos}.documents.azure.com:443/" if cosmos else "",
        "cosmosDatabaseName": get("cosmosDatabaseName"),
        "cosmosContainerName": get("cosmosContainerName"),
        "storageBlobEndpoint": f"https://{storage}.blob.core.windows.net/" if storage else "",
        "coalChuteContainerName": get("coalChuteContainerName"),
        "sqlServerFqdn": f"{sql}.database.windows.net" if sql else "",
        "sqlDatabaseName": get("sqlDatabaseName"),
    }
