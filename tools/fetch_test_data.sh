#!/bin/sh
# Fetch a real GoldSrc BSP v30 for tests. Not committed: it is Valve's asset.
set -e
mkdir -p data
curl -sL -o data/c1a0.bsp https://raw.githubusercontent.com/sbuggay/bspview/HEAD/docs/bsp/halflife_c1a0.bsp
ls -l data/c1a0.bsp
