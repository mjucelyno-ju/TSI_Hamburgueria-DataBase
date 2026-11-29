using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HamburgueriaApp
{
    // Continuação da classe FormInicial (partial).
    // Cria os dois botões de teste POR CÓDIGO, no painel do topo (pnlTopo).
    // Não precisa mexer no Designer nem ligar eventos na janela Propriedades.
    public partial class FormInicial
    {
        // OnLoad roda DEPOIS do evento Load do formulário. Assim, nada que o Load faça
        // (como reorganizar os controles) consegue apagar os botões.
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CriarBotoesTransacao();
        }

        private void CriarBotoesTransacao()
        {
            Button btnTeste = NovoBotaoTopo("Pedido de teste");
            btnTeste.Click += PedidoTeste_Click;

            Button btnErro = NovoBotaoTopo("Testar rollback");
            btnErro.Click += PedidoErro_Click;

            const int margem = 16;
            int x = ClientSize.Width - margem - btnErro.Width;
            btnErro.Location = new Point(x, 15);
            btnTeste.Location = new Point(x - 10 - btnTeste.Width, 15);

            pnlTopo.Controls.Add(btnTeste);
            pnlTopo.Controls.Add(btnErro);
            btnTeste.BringToFront();
            btnErro.BringToFront();
        }

        private static Button NovoBotaoTopo(string texto)
        {
            var b = new Button();
            b.Text = texto;
            b.Size = new Size(140, 30);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Color.FromArgb(245, 166, 35);
            b.ForeColor = Color.FromArgb(62, 39, 35);
            b.Cursor = Cursors.Hand;
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right; // acompanha a borda direita ao redimensionar
            return b;
        }

        // BOTÃO 1 - Pedido válido: termina em COMMIT.
        // ATENÇÃO: grava de verdade (pedido, itens, pagamento e baixa de estoque).
        private void PedidoTeste_Click(object sender, EventArgs e)
        {
            try
            {
                var itens = new List<ItemNovoPedido>
                {
                    new ItemNovoPedido { IdProduto = 1, Quantidade = 1 },
                    new ItemNovoPedido { IdProduto = 4, Quantidade = 1 }
                };

                ResultadoPedido r = PedidoService.RegistrarPedido(1, "Retirada", "Pix", itens);

                MessageBox.Show(
                    "COMMIT: pedido " + r.IdPedido + " registrado.\nTotal: " + r.Total.ToString("C2"),
                    "Pedido registrado", MessageBoxButtons.OK, MessageBoxIcon.Information);

                // Mostra a tabela de pedidos já com o novo registro
                cmbTabelas.SelectedItem = "Pedidos";
                btnCarregar.PerformClick();
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "ROLLBACK: pedido não registrado",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // BOTÃO 2 - Falha provocada no meio da transação: termina em ROLLBACK.
        // O item 1 é válido, o item 2 (produto 99999) não existe. Nada pode ficar gravado.
        private void PedidoErro_Click(object sender, EventArgs e)
        {
            int pedidosAntes = Contar("SELECT COUNT(*) FROM pedidos");
            int estoqueAntes = Contar("SELECT COALESCE(SUM(quantidade_estoque), 0) FROM ingredientes");

            string motivo;
            try
            {
                var itens = new List<ItemNovoPedido>
                {
                    new ItemNovoPedido { IdProduto = 1, Quantidade = 1 },
                    new ItemNovoPedido { IdProduto = 99999, Quantidade = 1 }
                };

                PedidoService.RegistrarPedido(1, "Retirada", "Pix", itens);
                motivo = "(a falha não aconteceu; confira os IDs de produto)";
            }
            catch (Exception ex)
            {
                motivo = ex.Message;
            }

            int pedidosDepois = Contar("SELECT COUNT(*) FROM pedidos");
            int estoqueDepois = Contar("SELECT COALESCE(SUM(quantidade_estoque), 0) FROM ingredientes");

            bool igual = pedidosAntes == pedidosDepois && estoqueAntes == estoqueDepois;

            MessageBox.Show(
                "Falha provocada: " + motivo + "\n\n" +
                "Pedidos:  antes " + pedidosAntes + "  |  depois " + pedidosDepois + "\n" +
                "Estoque total:  antes " + estoqueAntes + "  |  depois " + estoqueDepois + "\n\n" +
                (igual
                    ? "Nada foi gravado: a transação foi desfeita por completo (atomicidade)."
                    : "ATENÇÃO: os números mudaram; a transação não foi desfeita."),
                "Teste de ROLLBACK", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private int Contar(string sql)
        {
            using (var conn = Conexao.ObterConexao())
            {

                conn.Open();
                using (var cmd = new Npgsql.NpgsqlCommand(sql, conn))
                {
                    return Convert.ToInt32(cmd.ExecuteScalar());
                }
            }
        }
    }
}