# adpdf's container image (#1089), ghcr.io/adcodicem/adpdf, built by container-image.sh from the linux-musl-x64
# executable a release attaches and its notices, byte for byte: the build context holds them, the executable named
# adpdf, and this file. container-image-check.sh runs what it builds before anything is pushed.
#
# Alpine is the release the executable is linked on (pack-native.yml), pinned by digest, which Renovate refreshes
# (renovate.json); a person moves the release, in both places.
FROM docker.io/library/alpine:3.24@sha256:f59abe656b692d901e184be3445e084786602108599d2a51d229c0f5a48c71bf

LABEL org.opencontainers.image.title="adpdf" \
      org.opencontainers.image.description="Read, validate, repair, merge and split PDF documents." \
      org.opencontainers.image.source="https://github.com/AdCodicem/AdCodicem.Pdf" \
      org.opencontainers.image.url="https://adcodicem.github.io/AdCodicem.Pdf/" \
      org.opencontainers.image.licenses="MIT" \
      org.opencontainers.image.vendor="AdCodicem"

# The executable links only musl, and loads OpenSSL's libssl when it writes; it needs no ICU (InvariantGlobalization).
# The upgrade takes the fixes Alpine published since the digest. The user owns nothing: a document is read from, and
# written to, the directory mounted on /work, as the user the container is run as.
RUN apk upgrade --no-cache \
 && apk add --no-cache libssl3 \
 && addgroup -S -g 10001 adpdf \
 && adduser -S -D -H -h /work -s /sbin/nologin -u 10001 -G adpdf adpdf

COPY --chmod=0755 adpdf /usr/bin/adpdf
COPY --chmod=0644 NOTICE LICENSE-arlington-pdf-model LICENSE-dotnet.txt THIRD-PARTY-NOTICES-dotnet.txt \
     /usr/share/doc/adpdf/

USER 10001:10001
WORKDIR /work
ENTRYPOINT ["/usr/bin/adpdf"]
