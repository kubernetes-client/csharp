#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

usage() {
    echo "Usage: bash .devcontainer/e2e.sh [smoke|full]"
    echo "       bash .devcontainer/e2e.sh {net9.0|net10.0|aot} [dotnet-test-filter]"
}

suite=${1:-smoke}
case "$suite" in
    -h|--help) usage; exit 0 ;;
    smoke|full) max_args=1 ;;
    net9.0|net10.0|aot) max_args=2 ;;
    *) usage >&2; exit 2 ;;
esac
if (( $# > max_args )); then
    usage >&2
    exit 2
fi

for tool in docker kind kubectl dotnet; do
    if ! command -v "$tool" >/dev/null; then
        echo "Missing $tool. Reopen this repository in its dev container." >&2
        exit 1
    fi
done
docker info >/dev/null

# Never merge with the developer's kubeconfig, even during cluster deletion.
work=$(mktemp -d /tmp/k8s-csharp-XXXXXXXXXX)
cluster=$(basename "$work" | tr '[:upper:]' '[:lower:]')
export KUBECONFIG="$work/config" KIND_EXPERIMENTAL_PROVIDER=docker
kube() {
    kubectl --kubeconfig="$KUBECONFIG" --context="kind-$cluster" "$@"
}

cleanup() {
    local status=$?
    if (( status != 0 )) && [[ -s "$KUBECONFIG" ]]; then
        kube --request-timeout=10s get pods -A -o wide >&2 || true
        kube --request-timeout=10s get events --sort-by=.metadata.creationTimestamp >&2 || true
    fi
    kind delete cluster --name "$cluster" --kubeconfig "$KUBECONFIG" || status=1
    rm -f "$KUBECONFIG" "$work/skip.log"
    rmdir "$work"
    exit "$status"
}
trap cleanup EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

kind create cluster --name "$cluster" --image kindest/node:v1.32.2 --kubeconfig "$KUBECONFIG" --wait 3m
kube wait --for=condition=Ready nodes --all --timeout=120s
kube wait --for=create serviceaccount/default --timeout=60s

run_tests() {
    local project=$1 framework=$2 filter=${3:-}
    local args=()
    if [[ -n "$filter" ]]; then
        args+=(--filter "$filter")
    fi
    echo "Running $project ($framework)${filter:+ $filter}"
    rm -f "$work/skip.log"
    K8S_E2E_MINIKUBE=1 dotnet test "tests/$project" -f "$framework" "${args[@]}" \
        -p:BuildInParallel=false -clp:ErrorsOnly --logger "SkipTestLogger;file=$work/skip.log" \
        -- RunConfiguration.TestSessionTimeout=600000 RunConfiguration.TreatNoTestsAsError=true
    # SkipTestLogger opens the file for every result, but only writes skipped names.
    if [[ ! -f "$work/skip.log" ]]; then
        echo "No test results reported for $project ($framework)." >&2
        exit 1
    elif [[ -s "$work/skip.log" ]]; then
        echo "Unexpected skipped tests:" >&2
        cat "$work/skip.log" >&2
        exit 1
    fi
}

# Suites share fixed resource names and must not run in parallel.
case "$suite" in
    smoke) run_tests E2E.Tests net10.0 'FullyQualifiedName~SimpleTest|FullyQualifiedName~CordonTest' ;;
    full)
        run_tests E2E.Tests net9.0
        run_tests E2E.Tests net10.0
        run_tests E2E.Aot.Tests net10.0
        ;;
    aot) run_tests E2E.Aot.Tests net10.0 "${2:-}" ;;
    *) run_tests E2E.Tests "$suite" "${2:-}" ;;
esac
