# 记录为什么使用ECS模式开发

本文记录开发Ciallo的核心数据系统，设计EC模式+数据库的原因。

- OOP的Refused Bequest问题：Ciallo明显是一个需要开发很多年的软件，鬼知道我未来要开发什么功能，使用常规的OOP+树/图结构的序列化必然会出现Refused Bequest，使用组件模式获得最大的可扩展性。
- 无参照案例：ECS和数据库的结合我在使用前没有见到过实际案例，但是开始使用后发现虽然不是主流，但是类似案例绝对先前就有，不算原创，估计不少人能想到二者的对应关系，但是开始用的时候是自己琢磨出来的。
- 兼容性：我很讨厌写数据库迁移的代码，感觉没有在创造新东西没有成就感，但是AI最喜欢操作数据库了（问题以意想不到的方式被解决）。
- 并没有扔掉OOP：继承多态还是很适合表达Ciallo的视觉内容，只不过它们被分散到了各个子系统中按需使用，比如prefab系统--负责创建entity时的行为，它就用了很传统的OOP：StrokeBrush继承Brush基类又继承全局的基类。这样OOP对架构的影响力被限制在一个子系统内。
- 使用ECS库带来的好处：

相比于`entity.Get<ComponentClass>()`，理论上可以这么写组件式代码来获得代码静态安全：
```
class StrokeBrush
{
    CommonBrushSetting component1;
    StrokeBrushSetting component2;
    CanvasObjectSetting component3;
    // ...
}
```
但是这样也有弊端：没有ECS的System的横向查询带来的便利了，比如在树形文档中遍历所有线条并修改它们的笔刷，需要从Root开始遍历所有图层和叶节点找到线条--这就是系统的耦合，说不定哪天就要加入时间线系统开始做动画呢？原来查询树形结构的代码就没法用了。

而Ciallo利用ECS的system的查询能力，直接遍历拥有`class StrokeSetting`组件的实体并修改上面的笔刷数据（具体业务逻辑比这里说的复杂一写），也根本不用管`Class` or `Struct`,或者是否利用system原本设计的缓存友好，业务上根本没有千万或者亿级多的线条需要修改--哪怕有，这种一次性操作让用户卡一会儿也问题不大。

- AI理解ECS吗？我本以为非静态安全的设计会给AI带来阻碍，结果开发的时候发现哪怕是GPT5时代的AI，都不会搞错组件类，完全不会犯低级错误比如`entity.Get<ACompoentClassNotBelongingToTheEntity>()`。不过System的使用可能需要专门调教，在上述的遍历文档的例子中，AI很有可能选择去遍历图层树去找线条。