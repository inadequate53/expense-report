import json

from docengine.extract.fiscal import parse_fiscal_qr
from docengine.synth.__main__ import main
from docengine.synth.generate import SPECIAL_VARIANTS, generate


def test_generates_dataset_with_ground_truth(tmp_path) -> None:
    entries = generate(tmp_path, count=12, seed=1)
    truth = json.loads((tmp_path / "ground_truth.json").read_text(encoding="utf-8"))
    assert len(truth["documents"]) == len(entries) >= 12
    variants = {doc["variant"] for doc in truth["documents"]}
    assert set(SPECIAL_VARIANTS) - {"duplicate_pair"} <= variants
    for doc in truth["documents"]:
        assert (tmp_path / doc["path"]).is_file()
        assert doc["path"].startswith("Июль 2026/")
        assert "date" in doc["expected"]


def test_generation_is_reproducible(tmp_path) -> None:
    first = generate(tmp_path / "a", count=8, seed=5)
    second = generate(tmp_path / "b", count=8, seed=5)
    assert [e.path for e in first] == [e.path for e in second]
    assert [e.expected for e in first] == [e.expected for e in second]


def test_qr_strings_in_truth_are_valid(tmp_path) -> None:
    for entry in generate(tmp_path, count=10, seed=3):
        if "fn" in entry.expected:
            assert len(entry.expected["fn"]) == 16


def test_cli_refuses_non_empty_dir(tmp_path, capsys) -> None:
    (tmp_path / "x.txt").write_text("x")
    assert main([str(tmp_path)]) == 2
    assert parse_fiscal_qr("t=20260101T0000&s=1&fn=1&i=1&fp=1") is not None
