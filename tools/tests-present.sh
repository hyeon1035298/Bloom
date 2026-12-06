#!/usr/bin/env bash
# Whether the pre-push test steps can run here. tests/ is not in the repository (it is kept as its own local repository
# in the main checkout), so a plain clone skips the test steps. A linked worktree of a checkout that has the tests must
# bring them along: skipping there would let a push out untested.
# Exit 0: tests are here, run them. Exit 3: a plain clone without tests, skip. Exit 1: a worktree without them.
[ -d tests/Bloom.Tests ] && exit 0
common=$(git rev-parse --path-format=absolute --git-common-dir)
gitdir=$(git rev-parse --path-format=absolute --git-dir)
main=$(dirname "$common")
if [ "$common" != "$gitdir" ] && [ -d "$main/tests/Bloom.Tests" ]; then
  echo "This worktree has no tests/. Bring them from the main checkout first:" >&2
  echo "  git clone \"$main/tests\" tests" >&2
  exit 1
fi
exit 3
