#!/usr/bin/env bash
set -euo pipefail
umask 077
work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
run=(docker run --rm --user "$(id -u):$(id -g)" -e HOME=/tmp)
case "$1" in
  gitleaks)
    test "$(git rev-parse --is-shallow-repository)" = false || {
      echo "Full checkout required for history scan" >&2
      exit 1
    }
    git bundle create "$work/history.bundle" HEAD
    "${run[@]}" -i --network none --entrypoint sh ghcr.io/gitleaks/gitleaks:v8.30.1 -ec '
      cat > /tmp/history.bundle
      git -c advice.detachedHead=false -c init.defaultBranch=main clone -q /tmp/history.bundle /tmp/repo
      cd /tmp/repo
      git rev-parse --verify HEAD >&2
      gitleaks git --log-opts=HEAD --redact=100 --no-banner --no-color --exit-code 0 --report-format json --report-path /dev/stdout
    ' < "$work/history.bundle" > "$work/raw.json" 2> "$work/log" || { cat "$work/log" >&2; exit 1; }
    cat "$work/log" >&2
    grep -Eq '[1-9][0-9]* commits? scanned' "$work/log"
    ;;
  semgrep)
    git archive HEAD:src | "${run[@]}" -i --entrypoint sh semgrep/semgrep:1.190.0 -ec '
      mkdir /tmp/source
      cd /tmp/source
      tar -xf -
      semgrep scan --config p/csharp --metrics=off --disable-version-check --jobs 2 --quiet --json .
    ' > "$work/raw.json"
    ;;
  trivy)
    docker image save "${ECR_REGISTRY}/${ECR_REPOSITORY}:${BUILD_NUMBER}" |
      "${run[@]}" -i --entrypoint sh aquasec/trivy:0.77.0 -ec '
        cat > /tmp/image.tar
        trivy image --input /tmp/image.tar --cache-dir /tmp/trivy --scanners vuln --no-progress --format json --exit-code 0
      ' > "$work/raw.json"
    ;;
  *) exit 2 ;;
esac

# Only publish selected metadata. Raw findings may contain secrets or source code.
python3 - "$1" "$work/raw.json" <<'PY'
import json
import sys

scanner, path = sys.argv[1:]
with open(path) as source:
    data = json.load(source)
findings = []
if scanner == "gitleaks":
    if not isinstance(data, list):
        sys.exit("Invalid Gitleaks report")
    for item in data:
        findings.append({k: item[k] for k in ("RuleID", "File", "StartLine", "Commit")})
elif scanner == "semgrep":
    if not data["paths"]["scanned"]:
        sys.exit("Semgrep scanned no files")
    for item in data["results"]:
        findings.append(dict(rule=item["check_id"], file=item["path"],
                             line=item["start"]["line"], severity=item["extra"]["severity"]))
else:
    if not data["Results"]:
        sys.exit("Trivy returned no targets")
    for target in data["Results"]:
        for item in target.get("Vulnerabilities") or []:
            findings.append({k: item.get(k) for k in
                             ("VulnerabilityID", "PkgName", "InstalledVersion", "FixedVersion", "Severity")})
errors = len(data["errors"]) if scanner == "semgrep" else 0
print(json.dumps(dict(scanner=scanner, count=len(findings), errors=errors,
                      findings=findings), indent=2))
print(scanner, "findings:", len(findings), "scan errors:", errors, file=sys.stderr)
if errors:
    sys.exit(42)
PY
