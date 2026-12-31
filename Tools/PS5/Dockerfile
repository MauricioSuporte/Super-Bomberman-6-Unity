FROM ubuntu:24.04
# The locale decides the link order. Without it the program works, but is not byte-identical.
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends ca-certificates bash git curl wget unzip zip xz-utils file rsync patch make gcc g++ libc6-dev python3 python3-yaml clang-18 clang lld-18 lld llvm-18 llvm zlib1g-dev locales && git config --system --add safe.directory '*' && localedef -i en_US -f UTF-8 en_US.UTF-8
ENV LC_ALL=en_US.UTF-8
