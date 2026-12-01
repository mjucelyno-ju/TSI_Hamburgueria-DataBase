using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace HamburgueriaApp
{
    // Parte da classe FormInicial, onde são criados os botões de teste.
    public partial class FormInicial
    {
        // Executa depois que o formulário é carregado.
        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            CriarBotoesTransacao();
        }
        // Cria os botões de transação no painel superior.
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

        // Botão 1 - Faz o cadastro do pedido.
        // Se tudo der certo, as informações são salvas no banco de dados.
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

        // Botão 2 - Teste de erro na transação.
        // Como o segundo produto não existe, a transação é desfeita
        // e nenhum dos itens é salvo no banco.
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