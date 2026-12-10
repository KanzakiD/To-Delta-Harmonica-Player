# tools

生成文档配图的脚本。改界面或改音阶后，图要跟着更新。

全部命令都在**仓库根目录**执行。

```bash
python tools/_gen_keymap.py   # docs/images/keymap.png —— 键位与音阶图
python tools/_gen_flow.py     # docs/images/flow.png   —— 曲谱到输出的链路图
python tools/_gen_ui.py       # docs/images/ui.png     —— 界面截图 + 区域标注
```

依赖 `pillow` 与 Windows 自带的微软雅黑（`C:/Windows/Fonts/msyh.ttc`）。

## 更新界面标注图

1. 重新截图并覆盖原图：

   ```bash
   ./src/DeltaHarmonica/bin/Release/net10.0-windows/DeltaHarmonica.exe --shot docs/images/ui_raw.png
   ```

2. 跑 `python tools/_gen_ui.py`；
3. **打开生成图人工核对**六个框是否还框在对应区域上。布局一改，坐标就会偏，
   这一步不能省——脚本只能保证画，不能保证画得对。

坐标写死在 `_gen_ui.py` 的 `regions` 列表里，格式是 `(编号, (x0,y0,x1,y1), (徽章x,徽章y))`。
徽章坐标是手工避让文字后定下来的，改布局时一起调。
