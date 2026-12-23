"""The wrapper: check, status, and all."""

from __future__ import annotations

from typing import Any

import pytest

import northpoleloader.__main__ as wrapper
from conftest import OutputFolder
from northpoleloader.common import LoaderError


@pytest.fixture
def signed_in(monkeypatch: pytest.MonkeyPatch) -> None:
    monkeypatch.setattr(wrapper, "az", lambda *arguments, what: {"user": "elf@northpole", "subscription": "Sleigh"})


def fake_checks(monkeypatch: pytest.MonkeyPatch, results: dict[str, Any]) -> None:
    for loader in wrapper.LOADERS:
        def check(context: Any, args: Any, result: Any = results[loader.NAME]) -> str:
            if isinstance(result, BaseException):
                raise result
            return result
        monkeypatch.setattr(loader, "check", check)


def test_check_passes_without_generator_output(output: OutputFolder, signed_in: None,
                                               monkeypatch: pytest.MonkeyPatch,
                                               capsys: pytest.CaptureFixture[str]) -> None:
    fake_checks(monkeypatch, {"cosmos": "ok", "coal": "ok", "sql": "ok", "lakehouse": "ok"})
    assert output.run("check") == 0  # The folder has no manifest.json.
    assert "All checks passed" in capsys.readouterr().err


def test_check_reports_every_failure(output: OutputFolder, signed_in: None, monkeypatch: pytest.MonkeyPatch,
                                     capsys: pytest.CaptureFixture[str]) -> None:
    missing = ImportError("No module named 'pyodbc'", name="pyodbc")
    fake_checks(monkeypatch, {"cosmos": RuntimeError("403 Forbidden"), "coal": "ok", "sql": missing,
                              "lakehouse": LoaderError("No lakehouse named 'SilverLakehouse'.")})
    assert output.run("check") == 1
    err = capsys.readouterr().err
    assert "FAIL  cosmos: 403 Forbidden" in err and "PASS  coal: ok" in err
    assert "FAIL  sql: a package is missing (pyodbc)" in err and "3 check(s) failed" in err


def test_check_stops_without_resource_names(output: OutputFolder, signed_in: None, fake_outputs: dict[str, str],
                                          capsys: pytest.CaptureFixture[str]) -> None:
    fake_outputs.clear()
    assert output.run("check") == 1
    assert "gives no value for 'cosmosAccountEndpoint'" in capsys.readouterr().err


def test_status_reports_an_unreachable_destination_and_goes_on(output: OutputFolder,
                                                               monkeypatch: pytest.MonkeyPatch,
                                                               capsys: pytest.CaptureFixture[str]) -> None:
    output.save()
    for loader in wrapper.LOADERS:
        def status(context: Any, name: str = loader.NAME) -> None:
            if name == "cosmos":
                raise LoaderError("no deployment")
            wrapper.log(f"  {name}: fine")
        monkeypatch.setattr(loader, "status", status)
    assert output.run("status") == 0
    err = capsys.readouterr().err
    assert "cosmos: no deployment" in err and "lakehouse: fine" in err


def test_all_stops_at_the_first_failure(output: OutputFolder, monkeypatch: pytest.MonkeyPatch) -> None:
    output.save()
    ran: list[str] = []
    for loader in wrapper.LOADERS:
        def run(context: Any, args: Any, name: str = loader.NAME) -> int:
            assert args.dry_run and not getattr(args, "force", False)
            ran.append(name)
            return 1 if name == "coal" else 0
        monkeypatch.setattr(loader, "run", run)
    assert output.run("all", "--dry-run") == 1
    assert ran == ["cosmos", "coal"]
