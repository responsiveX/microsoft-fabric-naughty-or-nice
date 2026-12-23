"""The resource names come from the infra parameter file and the template defaults."""

from __future__ import annotations

import shutil
from pathlib import Path

import pytest

from northpoleloader import targets

# A parameter file with made-up names, built against the real infra/main.bicep. The test does not use
# infra/main.bicepparam, which holds the names of your own environment.
FIXTURE_PARAMETER_FILE = Path(__file__).resolve().parent / "fixtures" / "targets.bicepparam"


@pytest.mark.skipif(shutil.which("az") is None, reason="needs the Azure CLI with Bicep")
def test_parameter_file_gives_every_name_the_loaders_need() -> None:
    names = targets.read_deployment_outputs(None, FIXTURE_PARAMETER_FILE)
    assert names.values == {
        "cosmosAccountName": "cosmos-test",
        "cosmosAccountEndpoint": "https://cosmos-test.documents.azure.com:443/",
        "cosmosDatabaseName": "NorthPole",
        "cosmosContainerName": "GreatScrollArchive",
        "storageBlobEndpoint": "https://sttest.blob.core.windows.net/",
        "coalChuteContainerName": "coal-chute",
        "sqlServerFqdn": "sqltest.database.windows.net",
        "sqlDatabaseName": "testdb",
    }


def test_missing_parameter_file(tmp_path) -> None:
    with pytest.raises(targets.LoaderError, match="doesn't exist"):
        targets.read_deployment_outputs(None, tmp_path / "none.bicepparam")


def test_resource_group_is_required_only_when_used() -> None:
    outputs = targets.DeploymentOutputs(None, "main.bicepparam", {})
    with pytest.raises(targets.LoaderError, match=targets.RESOURCE_GROUP_VARIABLE):
        outputs.require_resource_group()
    assert targets.DeploymentOutputs("rg-test", "main.bicepparam", {}).require_resource_group() == "rg-test"
