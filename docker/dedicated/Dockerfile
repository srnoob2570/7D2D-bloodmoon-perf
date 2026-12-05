FROM debian:bookworm-slim

ENV DEBIAN_FRONTEND=noninteractive

RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates \
    libgcc-s1 \
    libstdc++6 \
    netcat-openbsd \
    procps \
    tzdata \
    && rm -rf /var/lib/apt/lists/*

RUN mkdir -p /opt/7d2d /data /etc/7d2d

COPY serverconfig.xml /etc/7d2d/serverconfig.xml
COPY serveradmin.xml /etc/7d2d/serveradmin.xml
COPY entrypoint.sh /usr/local/bin/entrypoint.sh
RUN chmod 755 /usr/local/bin/entrypoint.sh

EXPOSE 26900/tcp 26900-26903/udp 8080/tcp 8081/tcp

ENTRYPOINT ["/usr/local/bin/entrypoint.sh"]
