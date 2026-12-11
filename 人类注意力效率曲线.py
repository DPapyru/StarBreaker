import matplotlib.pyplot as plt
from matplotlib import font_manager
from matplotlib.widgets import Slider
import numpy as np

""" 纯AI生成: 人类注意力效率曲线图

def 设置中文字体():
    """自动查找系统里可用的中文字体，防止图表中文显示成方框。"""
    候选字体 = [
        "Noto Sans CJK SC",
        "WenQuanYi Micro Hei",
        "PingFang SC",
        "Microsoft YaHei",
        "SimHei",
        "Arial Unicode MS",
    ]
    已安装字体 = {f.name for f in font_manager.fontManager.ttflist}
    for 字体 in 候选字体:
        if 字体 in 已安装字体:
            plt.rcParams["font.sans-serif"] = [字体]
            break
    plt.rcParams["axes.unicode_minus"] = False


def 生成阶段序列(阶段总数):
    """生成从第 1 阶段到第 n 阶段的整数序列（n = 阶段总数）。"""
    数量 = max(1, int(round(阶段总数)))
    return np.arange(1, 数量 + 1)


def 计算注意力效率(阶段数组, 初始效率, 衰减系数, 事情数量, 持续时长, 限制上限为一=True):
    """
    计算第 1 到第 n 阶段中，每个阶段结束时的注意力效率 A_H(m)。
    n 是你设定的“阶段总数”，代表一共经历了多少个阶段。
    """
    基准事情数 = 1.0
    基准时长 = 1.0

    # 每个阶段带来的损耗增量：ln(1 + (I * T) / (I_0 * T_0))
    单阶段损耗 = np.log1p((事情数量 * 持续时长) / (基准事情数 * 基准时长))
    # 走到第 m 个阶段时的累积损耗 S_m
    累计损耗 = 阶段数组 * 单阶段损耗

    效率值 = 初始效率 / (1.0 + 衰减系数 * 累计损耗)
    if 限制上限为一:
        return np.minimum(1.0, 效率值)
    return 效率值


def 主程序():
    设置中文字体()

    # 默认参数设置
    默认初始效率 = 1.0
    默认衰减系数 = 0.2
    默认事情数量 = 2.0
    默认持续时长 = 2.0
    默认阶段数_n = 20

    阶段序列 = 生成阶段序列(默认阶段数_n)
    效率_有上限 = 计算注意力效率(
        阶段序列,
        默认初始效率,
        默认衰减系数,
        默认事情数量,
        默认持续时长,
        限制上限为一=True,
    )
    效率_无上限 = 计算注意力效率(
        阶段序列,
        默认初始效率,
        默认衰减系数,
        默认事情数量,
        默认持续时长,
        限制上限为一=False,
    )

    画布, 坐标轴 = plt.subplots(figsize=(9, 6.2))
    plt.subplots_adjust(bottom=0.39)

    (折线_有上限,) = 坐标轴.plot(
        阶段序列,
        效率_有上限,
        marker="o",
        linewidth=2,
        label="注意力效率（上限截断为 1）",
    )
    (折线_无上限,) = 坐标轴.plot(
        阶段序列,
        效率_无上限,
        linestyle="--",
        linewidth=1.5,
        alpha=0.75,
        label="注意力效率（无上限截断）",
    )

    坐标轴.set_title("注意力效率随阶段推进的变化（n 为总阶段数）")
    坐标轴.set_xlabel("经历的阶段数 n（从第 1 阶段到第 n 阶段）")
    坐标轴.set_ylabel("注意力效率")
    坐标轴.set_ylim(0, 1.1)
    坐标轴.grid(True, linestyle=":", alpha=0.6)
    坐标轴.legend()

    # 底部五个滑动条：新增“阶段数 n”，可直接拉大看更长周期的衰减
    滑块_阶段数 = Slider(
        plt.axes([0.20, 0.27, 0.62, 0.028]),
        "阶段数 n",
        1,
        100,
        valinit=默认阶段数_n,
        valstep=1,
    )
    滑块_初始效率 = Slider(
        plt.axes([0.20, 0.22, 0.62, 0.028]),
        "初始效率",
        0.1,
        2.0,
        valinit=默认初始效率,
    )
    滑块_衰减系数 = Slider(
        plt.axes([0.20, 0.17, 0.62, 0.028]),
        "衰减系数",
        0.0,
        2.0,
        valinit=默认衰减系数,
    )
    滑块_事情数量 = Slider(
        plt.axes([0.20, 0.12, 0.62, 0.028]),
        "事情数量",
        0.0,
        10.0,
        valinit=默认事情数量,
    )
    滑块_持续时长 = Slider(
        plt.axes([0.20, 0.07, 0.62, 0.028]),
        "持续时长",
        0.0,
        10.0,
        valinit=默认持续时长,
    )

    def 拖动滑块更新(_数值):
        当前阶段序列 = 生成阶段序列(滑块_阶段数.val)
        新有上限 = 计算注意力效率(
            当前阶段序列,
            滑块_初始效率.val,
            滑块_衰减系数.val,
            滑块_事情数量.val,
            滑块_持续时长.val,
            限制上限为一=True,
        )
        新无上限 = 计算注意力效率(
            当前阶段序列,
            滑块_初始效率.val,
            滑块_衰减系数.val,
            滑块_事情数量.val,
            滑块_持续时长.val,
            限制上限为一=False,
        )

        折线_有上限.set_data(当前阶段序列, 新有上限)
        折线_无上限.set_data(当前阶段序列, 新无上限)

        坐标轴.set_xlim(0.5, len(当前阶段序列) + 0.5)
        最高纵轴 = max(1.1, float(np.max(新无上限)) * 1.1)
        坐标轴.set_ylim(0, 最高纵轴)
        画布.canvas.draw_idle()

    滑块_阶段数.on_changed(拖动滑块更新)
    滑块_初始效率.on_changed(拖动滑块更新)
    滑块_衰减系数.on_changed(拖动滑块更新)
    滑块_事情数量.on_changed(拖动滑块更新)
    滑块_持续时长.on_changed(拖动滑块更新)

    plt.show()


if __name__ == "__main__":
    主程序()
