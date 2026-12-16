# C4. Диаграмма контейнеров OpcUa.Bench

Диаграмма описывает целевую архитектуру стенда.
Веб-интерфейс работает в браузере. ASP.NET Core раздаёт его статические файлы. Планировщик сигналов и экземпляры OPC UA-сервера работают в процессе хоста. SQLite открывается хостом как локальный файл.

[Диаграмма компонентов хоста OpcUa.Bench](c4-components.md)

```model containers
bench-operator "Пользователь стенда" [person] -> webui "Web UI" [application]: настраивает стенд в браузере
bench-client-ui "Клиент OPC UA" [application] -> opcua-bench "OpcUa.Bench" [application]: подписывается на значения по opc.tcp
webui -> opcua-bench: читает и меняет конфигурацию, запускает и останавливает серверы по HTTP
opcua-bench -> bench-config "База конфигурации (SQLite)" [database]: читает и сохраняет конфигурацию по SQL
```


<!-- archtale:diagram containers -->
![](../diagrams/containers.drawio.svg)

