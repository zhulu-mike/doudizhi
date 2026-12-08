# 斗地主服务端镜像：编译 Go 运行时模块并打入 Nakama 官方镜像。
# 构建上下文为项目根目录：docker build -t doudizhu-server:3.22.0 .
#
# 注意：Nakama 的 Go plugin 要求编译工具链和参数与运行镜像完全一致，
# 因此必须使用与 nakama:3.22.0 配套的 nakama-pluginbuilder:3.22.0。

FROM heroiclabs/nakama-pluginbuilder:3.22.0 AS builder

WORKDIR /builder

# 依赖已 vendor 到 server/vendor（go mod vendor），构建过程无需访问 Go 模块代理。
COPY server/ ./

RUN go build --trimpath --buildmode=plugin -o /out/doudizhu.so .


FROM heroiclabs/nakama:3.22.0

COPY --from=builder /out/doudizhu.so /nakama/data/modules/doudizhu.so

# Nakama 默认入口：/nakama/nakama，模块启动时从 /nakama/data/modules 加载。
